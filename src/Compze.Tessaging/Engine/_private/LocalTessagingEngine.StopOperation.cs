using Compze.Internals.Logging;
using Compze.Internals.TransactionsBX;
using Compze.Threading;
using Compze.Threading.Tasks;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Engine._private;

sealed partial class LocalTessagingEngine
{
   internal enum StopTrigger
   {
      ExplicitStop,

      Disposal,

      InternalFatalFailure,

      Handover
   }

#pragma warning disable CA1001 // FinishAsync disposes the stop source only after its work and cancellation callbacks finish.
   internal sealed class StopOperation
   {
#pragma warning restore CA1001
      static readonly TimeSpan GracePeriod = TimeSpan.FromSeconds(30);
      static readonly TimeSpan FinalJoinDuration = TimeSpan.FromSeconds(5);

      internal static readonly TimeSpan HandoverTimeout = TimeSpan.FromMinutes(2);
      readonly LocalTessagingEngine _engine;
      readonly IMonitor _signals = IMonitor.New();
      readonly CancellationTokenSource _abortDrain = new();
      readonly TaskCompletionSource _forced = new(TaskCreationOptions.RunContinuationsAsynchronously);
      readonly TaskCompletionSource _attempt = new(TaskCreationOptions.RunContinuationsAsynchronously);
      readonly FailureGatherer _failures = new();
      Task _cancellationCallbacks = Task.CompletedTask;
      bool _phasesCompleted;
      readonly StopTimeline _timeline = new("waiting for its stopping work to start");
      readonly UnitOfWorkId? _stopCallerUnitOfWork;

      internal StopOperation(LocalTessagingEngine engine, StopTrigger trigger, UnitOfWorkId? stopCallerUnitOfWork)
      {
         _engine = engine;
         Trigger = trigger;
         _stopCallerUnitOfWork = stopCallerUnitOfWork;
      }

      internal StopTrigger Trigger { get; }

      //A repeated stop gets the final outcome once Stopped has reported the stop and the wait for the writers has ended, which
      //completes StoppingFinished.
      internal Task Attempt => _engine.Stopped.IsCompleted && _engine.StoppingFinished.IsCompleted ? _engine.StoppingFinished : _attempt.Task;
      internal bool IsWaitingAfterTimeout => _attempt.Task.IsCompleted && !_engine.StoppingFinished.IsCompleted;

      internal CancellationToken ForcedStopToken => _abortDrain.Token;

      internal int FailureCount => _failures.Count;

      internal void Force() => _signals.Locked(() =>
      {
         if(!_forced.TrySetResult() || _phasesCompleted) return;
         _cancellationCallbacks = _abortDrain.CancelAsync();
      });

      internal void Start() => _ = TransactionScopeBX.SuppressAmbientAsync(FinishAsync);

      internal void ReportPhase(string description) => _timeline.RecordPhaseStart(description);

      internal async Task RunPhaseAsync(string description, Func<Task> phase)
      {
         _timeline.RecordPhaseStart(description);
         if(!await _failures.RunAsync(phase).caf()) Force();
      }

      internal void RecordFailureWithoutForcingStop(Exception failure) => _failures.Add(failure);

      async Task FinishAsync()
      {
         var finalJoinTimeout = AwaitFinalJoinTimeoutAsync();
         _ = ForceOnFirstFatalFailureAsync();
         var work = Task.Run(() => TransactionScopeBX.SuppressAmbientAsync(RunPhasesAsync));
         var graceWait = Task.WhenAny(work, _forced.Task).WaitAsync(GracePeriod, _engine._clock);
         await graceWait.caf(ConfigureAwaitOptions.SuppressThrowing);

         TimeoutException? timeout = null;
         if(!work.IsCompleted)
         {
            Force();
            await Task.WhenAny(work, finalJoinTimeout).caf();
            if(!work.IsCompleted)
            {
               _engine._endpointLifecycle?.OnFinalJoinTimeout();
               var release = _engine._endpointLifecycle == null ? "" : " If disposal has been requested, the endpoint releases its resources on the thread pool once that work ends.";
               timeout = new TimeoutException($"{_engine.StopTargetDescription} had not stopped {FinalJoinDuration} after forced stop: it is still {_timeline.CurrentPhase}.{release} {_timeline.Describe()}{_engine.ObservationDispatcher.DescribeBusyObservers()} Thread pool: {ThreadPool.DescribeState()}");
               await FailAttemptAndMonitorRemainingWorkAsync(work, timeout).caf();
            }
         }

         await work.caf(ConfigureAwaitOptions.SuppressThrowing);
         var cancellationCallbacks = _signals.Locked(() =>
         {
            _phasesCompleted = true;
            return _cancellationCallbacks;
         });
         await cancellationCallbacks.caf(ConfigureAwaitOptions.SuppressThrowing);
         _abortDrain.Dispose();

         var failures = new List<Exception>();
         if(timeout != null) failures.Add(timeout);
         if(work.Exception != null) failures.AddRange(work.Exception.InnerExceptions);
         if(work.IsCanceled) failures.Add(new TaskCanceledException(work));
         if(cancellationCallbacks.Exception != null) failures.AddRange(cancellationCallbacks.Exception.InnerExceptions);
         if(Trigger == StopTrigger.Handover && _engine._endpointLifecycle is {} endpointLifecycle) failures.AddRange(await HandOverAsync(endpointLifecycle, finalJoinTimeout).caf());
         _engine.CompleteStopped(failures.Count switch { 0 => null, 1 => failures[0], _ => new AggregateException(failures) });
         if(_engine.StoppingFinished.Exception is {} failure) _attempt.TrySetException(failure.InnerExceptions);
         else _attempt.TrySetResult();
      }

      async Task<IReadOnlyList<Exception>> HandOverAsync(IEndpointLifecycle endpointLifecycle, Task finalJoinTimeout)
      {
         //Runs on a thread-pool thread, so that a disposal that blocks can't delay the timeout. Runs outside any transaction, as
         //the stop's phases do.
         var handover = Task.Run(() => TransactionScopeBX.SuppressAmbientAsync(() => endpointLifecycle.HandOverAsync(ReportPhase)));
         var handoverWait = Task.WhenAny(handover, finalJoinTimeout).WaitAsync(HandoverTimeout, _engine._clock);
         await handoverWait.caf(ConfigureAwaitOptions.SuppressThrowing);
         List<Exception> failures = [];
         if(!handover.IsCompleted)
         {
            var timeoutDescription = finalJoinTimeout.IsCompleted ? $"when its final join ended, {FinalJoinDuration} after its stop was forced" : $"{HandoverTimeout} after its stop's phases had ended";
            var timeout = new TimeoutException($"{_engine.StopTargetDescription} had not handed itself over {timeoutDescription}: it is still {_timeline.CurrentPhase}, and releases its process lock only once that has ended. {_timeline.Describe()}");
            failures.Add(timeout);
            await FailAttemptAndMonitorRemainingWorkAsync(handover, timeout).caf();
         }

         await handover.caf(ConfigureAwaitOptions.SuppressThrowing);
         if(handover.Exception != null) failures.AddRange(handover.Exception.InnerExceptions);
         return failures;
      }

      async Task FailAttemptAndMonitorRemainingWorkAsync(Task work, TimeoutException timeout)
      {
         _engine.Log().Critical(timeout, timeout.Message);
         _attempt.TrySetException(timeout);
         //A fatal failure can also arrive after an ordinary stop has already timed out.
         await Task.WhenAny(work, _engine._fatalFailures.FirstReported).caf();
         if(!work.IsCompleted) _engine.ReportFatalFailureBeforeStopCompletion(_timeline.CurrentPhase, timeout);
      }

      async Task AwaitFinalJoinTimeoutAsync()
      {
         await _forced.Task.caf();
         await Task.Delay(FinalJoinDuration, _engine._clock).caf();
      }

      async Task ForceOnFirstFatalFailureAsync()
      {
         await _engine._fatalFailures.FirstReported.caf();
         Force();
      }

      async Task RunPhasesAsync()
      {
         if(_engine._endpointLifecycle is {} endpointLifecycle) await endpointLifecycle.RunStopPhasesAsync(this, RunEngineStopPhasesAsync).caf();
         else await RunEngineStopPhasesAsync(unitsOfWork => ReportPhase(DescribePendingUnitsOfWork(unitsOfWork))).caf();
         _failures.ThrowIfAny($"{_engine.StopTargetDescription} failed in several phases of its stop.");
      }

      async Task RunEngineStopPhasesAsync(Action<IReadOnlyList<string>> reportPendingUnitsOfWork)
      {
         await RunPhaseAsync("closing it to units of work that would begin publishing or sending", () => _engine.CloseUnitOfWorkAdmissionAsync(reportPendingUnitsOfWork, _stopCallerUnitOfWork)).caf();
         await RunPhaseAsync("draining tevent observers", () => _engine.DrainAndStopObserversAsync(_stopCallerUnitOfWork)).caf();
      }

      static string DescribePendingUnitsOfWork(IReadOnlyList<string> unitsOfWork) =>
         $"waiting for units of work that began publishing through it to end: {string.Join("; ", unitsOfWork)}. The stop rejects any other that "
       + "would begin, and waits for these, so that what they commit is observed. Stop that work, or wait for it to end, before stopping the engine";
   }
}
