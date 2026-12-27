using Compze.Internals.UnitOfWork;
using Compze.Internals.Contracts;
using Compze.Internals.Logging;
using Compze.Internals.TransactionsBX;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Threading;
using Compze.Threading.Tasks;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Engine._private;

sealed partial class LocalTessagingEngine
{
   readonly FatalFailures _fatalFailures;

   readonly TimeProvider _clock;

   readonly IMonitor _stopRequests = IMonitor.New();
   readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
   //Completes when the stop has really finished. Stopped can complete earlier, with a fatal timeout, while the stop still has
   //running scopes and holds the process lock.
   readonly TaskCompletionSource _stopCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);
   readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
   //The number of fatal failures that had been reported when the stop finished, including those from its cleanup, even if Stopped
   //completed earlier. Disposal throws the failures that are reported after that.
   int _reportedFatalFailureCount;
   volatile StopOperation? _stopping;
   IEndpointLifecycle? _endpointLifecycle;

   internal Task StopCompletion => _stopCompletion.Task;

   internal bool HasReportedFatalFailureBeforeStopCompletion { get; private set; }

   internal bool HasStoppedOnInternalFatalFailure => _stopping?.Trigger == StopTrigger.InternalFatalFailure && _stopped.Task.IsFaulted;

   internal bool IsWaitingAfterStopTimeout => _stopping?.IsWaitingAfterTimeout == true;

   internal bool HasStopStarted => _stopping != null;

   internal bool HasHandoverStarted => _stopping?.Trigger == StopTrigger.Handover;

   internal bool HasFatalStopStarted => _stopping?.Trigger == StopTrigger.InternalFatalFailure;

   internal Task? CurrentStopAttempt => _stopping?.Attempt;

   internal Task StopOnFatalFailureTask { get; }

   string StopTargetDescription => _endpointLifecycle?.StopTargetDescription ?? "The LocalTessagingEngine of the container";

   internal void AttachEndpointLifecycle(IEndpointLifecycle endpointLifecycle) => _stopRequests.Locked(() =>
   {
      State.Assert(_endpointLifecycle == null, () => "An endpoint lifecycle is already attached to this engine.");
      State.Assert(_stopping == null, () => "An endpoint lifecycle cannot be attached after shutdown starts.");
      _endpointLifecycle = endpointLifecycle;
   });

   internal async Task StartOrJoinStopAsync(StopTrigger trigger, CancellationToken cancellationToken)
   {
      var stopping = _stopRequests.Locked(() =>
      {
         if(_stopping != null) return _stopping;
         _endpointLifecycle?.OnStopRequested();
         _stopping = new StopOperation(this, trigger, trigger == StopTrigger.Disposal ? FindDisposalUnitOfWork() : null);
         _stopping.Start();
         return _stopping;
      });
      var forcedStopRegistration = cancellationToken.Register(stopping.Force);
      try { await stopping.Attempt.caf(); }
      finally { await forcedStopRegistration.DisposeAsync().caf(); }
   }

   ///<summary>Also makes the commit of the unit of work fail if it has published or sent through the engine.</summary>
   UnitOfWorkId? FindDisposalUnitOfWork()
   {
      //refactor: since a plain container's disposal no longer starts the engine's stop, the only disposal that does is an endpoint's,
      //   and Endpoint.DisposeWithinStopTimeoutAsync first asserts that the unit of work it runs in hasn't published or sent through the
      //   engine. So LocalTessagingEngine.StopCallerCommitRejection looks unreachable, and the stop's exclusion of the unit of work it
      //   runs in, in UnitOfWorkAdmission.CloseAsync and TeventObservationDispatcher.StopAsync, may be too. Verify, and remove them.
      var unitOfWork = UnitOfWorkId.Current;
      if(Admission.HasAdmitted(unitOfWork)) new StopCallerCommitRejection(StopTargetDescription).EnsureEnlistedInAnyAmbientTransaction();
      return unitOfWork;
   }

   async Task StopOnFirstFatalFailureAsync()
   {
      if(await Task.WhenAny(_fatalFailures.FirstReported, _disposed.Task).caf() == _disposed.Task) return;
      this.Log().Critical($"{StopTargetDescription} stopping on a fatal failure");
      await StartOrJoinStopAsync(StopTrigger.InternalFatalFailure, new CancellationToken(canceled: true)).caf(ConfigureAwaitOptions.SuppressThrowing);
   }

   void ReportFatalFailureBeforeStopCompletion(string phase, TimeoutException timeout)
   {
      if(HasReportedFatalFailureBeforeStopCompletion) return;
      var failures = _fatalFailures.Reported;
      HasReportedFatalFailureBeforeStopCompletion = true;
      _stopped.SetException(new StoppedOnFatalFailureException(
         $"{StopTargetDescription} has a fatal failure. Work is still running ({phase}).{(_endpointLifecycle is {} endpointLifecycle ? $" {endpointLifecycle.DescribeRetainedResources(failures)}" : "")}",
         [..failures, timeout]));
   }

   void CompleteStopped(Exception? stoppingFailure)
   {
      var fatalFailures = _fatalFailures.Reported;
      _reportedFatalFailureCount = fatalFailures.Count;
      var failure = fatalFailures.Count == 0 ? stoppingFailure : new StoppedOnFatalFailureException(
         $"{StopTargetDescription} stopped on an internal fatal failure. {_endpointLifecycle?.FatalStopSummary ?? "It rejects every new unit of work that publishes through it."}",
         stoppingFailure is null ? fatalFailures : [..fatalFailures, stoppingFailure]);
      if(failure != null)
      {
         _stopCompletion.SetException(failure);
         _stopped.TrySetException(failure);
      }
      else
      {
         _stopCompletion.SetResult();
         _stopped.SetResult();
      }
   }

   internal IEnumerable<Exception> GetUnreportedStopFailures(Task? timedOutAttempt = null)
   {
      if(timedOutAttempt != null)
         return GetFailures(_stopCompletion.Task).Except(GetFailures(HasReportedFatalFailureBeforeStopCompletion ? _stopped.Task : timedOutAttempt));
      if(_stopping._assert().NotNull().Trigger == StopTrigger.Disposal) return _stopCompletion.Task.Exception?.InnerExceptions ?? [];
      if(!HasReportedFatalFailureBeforeStopCompletion) return [];
      return [..GetFailures(_stopCompletion.Task).Except(GetFailures(_stopped.Task))];

      static IEnumerable<Exception> GetFailures(Task task) => task.Exception?.Flatten().InnerExceptions ?? [];
   }

   internal IEnumerable<Exception> UnreportedFatalFailures => _fatalFailures.Reported.Skip(_reportedFatalFailureCount);

   public void Dispose()
   {
      if(!_disposed.TrySetResult()) return;
      State.Assert(StopCompletion.IsCompleted || HasHandoverStarted,
                   $"{StopTargetDescription} was disposed before it had stopped. Its observers run in scopes of its container, which cannot create scopes after its disposal has begun. First stop it with {nameof(ILocalTessagingEngine)}.{nameof(ILocalTessagingEngine.StopAsync)}, and then dispose its container.");
      if(_endpointLifecycle == null) ThrowUnreportedStopFailures();
   }

   void ThrowUnreportedStopFailures()
   {
      var failures = new FailureGatherer();
      failures.Add(GetUnreportedStopFailures());
      failures.Add(UnreportedFatalFailures);
      failures.ThrowIfAny($"{StopTargetDescription} was disposed. Several failures occurred during or after its stop that no other call reported.");
   }

   sealed class StopCallerCommitRejection : VolatileTransactionParticipant
   {
      readonly string _stopTarget;

      internal StopCallerCommitRejection(string stopTarget) => _stopTarget = stopTarget;

      protected override void OnPrepare() =>
         throw new InvalidOperationException($"{_stopTarget} was disposed in this unit of work, which has published or sent through it. Its stop cannot wait for this unit of work, and nothing can commit through it after its stop has begun. The unit of work is therefore rolled back. Dispose it after the unit of work has ended.");

      protected override void OnCommit() {}

      protected override void OnRollback() {}
   }
}
