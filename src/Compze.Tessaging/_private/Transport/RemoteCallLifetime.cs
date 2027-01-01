using Compze.Internals.Contracts;
using Compze.Threading.Tasks;
using Compze.Tessaging.Typermedia;

namespace Compze.Tessaging._private.Transport;

sealed class RemoteCallLifetime : IDisposable, IAsyncDisposable
{
   enum CancellationReason { None, Caller, Deadline, Endpoint, Handover }
   enum TokenCancellationMode { Inline, ThreadPool, DedicatedThread }
   readonly CancellationTokenSource _source = new();
   readonly CancellationToken _caller;
   readonly TokenCancellationMode _tokenCancellationMode;
   readonly IDisposable _deadlineTimer;
   readonly CancellationTokenRegistration _callerRegistration;
   readonly CancellationTokenRegistration _stopRegistration;
   readonly CancellationTokenRegistration _handoverRegistration;
   int _cancellationReason;
   Task? _cancellationTask;
   Thread? _cancellationThread;
   internal CancellationToken Token => _source.Token;
   internal bool DeadlineExpired => (CancellationReason)Volatile.Read(ref _cancellationReason) == CancellationReason.Deadline;

   ///<summary>Whether the endpoint cancelled the call because it hands over to its successor. The caller still waits for the<br/>
   /// response, unlike after the other reasons to cancel a call.</summary>
   internal bool IsCancelledByHandover => (CancellationReason)Volatile.Read(ref _cancellationReason) == CancellationReason.Handover;

   internal RemoteCallBudget Budget { get; }

   internal static RemoteCallLifetime CreateForCaller(RemoteCallBudget budget, CancellationToken caller) =>
      new(budget, TokenCancellationMode.Inline, caller, stopping: CancellationToken.None, handover: CancellationToken.None);

   internal static RemoteCallLifetime CreateForExecution(RemoteCallBudget budget, CancellationToken abandoned, CancellationToken stopping, CancellationToken handover) =>
      new(budget, TokenCancellationMode.ThreadPool, abandoned, stopping, handover);

   internal static RemoteCallLifetime CreateForSynchronousExecution(RemoteCallBudget budget, CancellationToken abandoned, CancellationToken stopping) =>
      new(budget, TokenCancellationMode.DedicatedThread, abandoned, stopping, handover: CancellationToken.None);

   RemoteCallLifetime(RemoteCallBudget budget, TokenCancellationMode tokenCancellationMode, CancellationToken caller, CancellationToken stopping, CancellationToken handover)
   {
      Budget = budget;
      _caller = caller;
      _tokenCancellationMode = tokenCancellationMode;
      if(budget.Expired) End(CancellationReason.Deadline);
      _deadlineTimer = RemoteCallTimer.Schedule(budget, () => End(CancellationReason.Deadline));
      _callerRegistration = caller.Register(() => End(CancellationReason.Caller));
      _stopRegistration = stopping.Register(() => End(CancellationReason.Endpoint));
      _handoverRegistration = handover.Register(() => End(CancellationReason.Handover));
   }

   void End(CancellationReason reason)
   {
      if(Interlocked.CompareExchange(ref _cancellationReason, (int)reason, (int)CancellationReason.None) != (int)CancellationReason.None) return;
      switch(_tokenCancellationMode)
      {
         case TokenCancellationMode.Inline:
            _source.Cancel();
            break;
         case TokenCancellationMode.ThreadPool:
            _cancellationTask = _source.CancelAsync();
            break;
         case TokenCancellationMode.DedicatedThread:
            //Run handler callbacks on a dedicated thread so they cannot block the timer thread.
            var cancellationThread = new Thread(_source.Cancel) { IsBackground = true, Name = "Compze.Tessaging cancelling a synchronous loopback call" };
            Volatile.Write(ref _cancellationThread, cancellationThread);
            cancellationThread.Start();
            break;
      }
   }

   internal void ThrowIfResultIsDiscarded()
   {
      if(!IsCancelledByHandover) Token.ThrowIfCancellationRequested();
   }

   internal bool IsCallCancellation(OperationCanceledException cancellation) => cancellation.CancellationToken == Token && Token.IsCancellationRequested;

   internal Exception CreateCallerException(OperationCanceledException cancellation) =>
      CreateCallerException(mayHaveExecuted: cancellation is RemoteCallCanceledException { MayHaveExecuted: true });

   Exception CreateCallerException(bool mayHaveExecuted)
   {
      if((CancellationReason)Volatile.Read(ref _cancellationReason) == CancellationReason.Caller)
         return new RemoteCallCanceledException(mayHaveExecuted, _caller);
      var cause = new TimeoutException($"The remote call deadline {Budget.Deadline.Instant:O} expired.");
      return mayHaveExecuted ? new TessageOutcomeUnknownException("The deadline expired. The request may already have been sent.", cause)
                             : new TessageNotExecutedException("The deadline expired before the request was sent.", cause);
   }

   public void Dispose()
   {
      State.Assert(_tokenCancellationMode != TokenCancellationMode.ThreadPool, () => $"This lifetime may still be cancelling its token on the thread pool. Dispose it with {nameof(DisposeAsync)}, which waits for the cancellation to complete.");
      _deadlineTimer.Dispose();
      _callerRegistration.Dispose();
      _stopRegistration.Dispose();
      _handoverRegistration.Dispose();
      Volatile.Read(ref _cancellationThread)?.Join();
      _source.Dispose();
   }

   public async ValueTask DisposeAsync()
   {
      State.Assert(_tokenCancellationMode != TokenCancellationMode.DedicatedThread, () => $"This lifetime of a synchronous execution may still be cancelling its token on a dedicated thread. Dispose it with {nameof(Dispose)}, which waits for that thread.");
      _deadlineTimer.Dispose();
      await _callerRegistration.DisposeAsync().caf();
      await _stopRegistration.DisposeAsync().caf();
      await _handoverRegistration.DisposeAsync().caf();
      try { if(_cancellationTask != null) await _cancellationTask.caf(); }
      finally { _source.Dispose(); }
   }
}
