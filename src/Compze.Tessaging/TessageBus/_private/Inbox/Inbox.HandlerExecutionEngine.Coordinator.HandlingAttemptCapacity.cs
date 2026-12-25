using Compze.Internals.Contracts;

namespace Compze.Tessaging.TessageBus._private.Inbox;

partial class Inbox
{
   partial class HandlerExecutionEngine
   {
      partial class Coordinator
      {
         sealed class HandlingAttemptCapacity(int maximumConcurrentHandlingAttempts)
         {
            readonly int _maximumConcurrentHandlingAttempts = maximumConcurrentHandlingAttempts;
            int _running;
            int _pendingRetries;
            bool _stopped;

            internal bool IsIdle => _running == 0;

            internal bool HasCapacity => !_stopped && _running < _maximumConcurrentHandlingAttempts;

            internal bool CanDispatchFromReadyQueue => HasCapacity && _pendingRetries == 0;

            internal void Stop() => _stopped = true;

            internal void OnHandlingAttemptStarted() => _running++;

            internal void OnHandlingAttemptEnded()
            {
               State.Assert(_running > 0, () => "A handling attempt ended with no handling attempts running.");
               _running--;
            }

            internal void OnRetryDue() => _pendingRetries++;

            internal void OnRetryStarted()
            {
               RemovePendingRetry();
               OnHandlingAttemptStarted();
            }

            internal void RemovePendingRetry()
            {
               State.Assert(_pendingRetries > 0, () => "Cannot remove a pending retry when no retries are pending.");
               _pendingRetries--;
            }
         }
      }
   }
}
