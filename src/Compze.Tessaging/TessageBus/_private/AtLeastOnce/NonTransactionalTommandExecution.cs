using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.Internals.Logging;
using Compze.Threading.Tasks;
using Compze.Tessaging.Administration;
using Compze.Tessaging.Administration._private.Tevents;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageBus.AtLeastOnce;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._private.Transport;
using Outcome = Compze.Tessaging.TessageBus._private.AtLeastOnce.NonTransactionalTommandRunner.Outcome;
using Compze.Tessaging.TessageBus._internal.AtLeastOnce;

namespace Compze.Tessaging.TessageBus._private.AtLeastOnce;

sealed class NonTransactionalTommandExecution(NonTransactionalTommandRunner runner, TransportTessage.Incoming input,
                                              EndpointId sender, NonTransactionalTommandRegistration registration, IAtLeastOnceTommand tommand)
{
   readonly NonTransactionalTommandRunner _runner = runner;
   readonly TransportTessage.Incoming _input = input;
   readonly EndpointId _sender = sender;
   readonly IAtLeastOnceTommand _tommand = tommand;
   readonly NonTransactionalTommandRegistration _registration = registration;

   internal async Task<Outcome> RunClaimedHandlingAttemptAsync(TommandExecutionJournal.Claim claim, CancellationToken stopping)
   {
      stopping.ThrowIfCancellationRequested();
      var tommand = _tommand;
      var scope = _runner.Scopes.BeginScope();
      await using var _ = scope.caf();
      var lifetime = new TommandHandlingAttemptLifetime(_runner.Clock, _registration.HandlingAttemptTimeout, stopping);
      try
      {
         var id = new TommandHandlingAttemptId(tommand.Id, claim.State.Number);
         var previous = claim.PreviousAttemptWithoutOutcome is {} number ? new TommandHandlingAttemptId(tommand.Id, number) : null;
         scope.Resolver.Resolve<TommandAttemptScope>().Start(new TommandHandlingAttempt(id, previous,
            scope.Resolver.Resolve<TommandAttemptRecorder>(), lifetime.Token));
         var invocation = _registration.InvokeAsync(tommand, scope.Resolver, lifetime);
         var end = await lifetime.Ended.caf();
         if(end == TommandHandlingAttemptLifetime.End.TimedOut)
            return await SettleTimeoutAsync(claim.State, invocation, lifetime, stopping).caf();

         await ((Task)invocation).caf(ConfigureAwaitOptions.SuppressThrowing);
         if(end == TommandHandlingAttemptLifetime.End.Stopped) throw new OperationCanceledException(stopping);
         if(end == TommandHandlingAttemptLifetime.End.Returned && !invocation.IsCompletedSuccessfully)
         {
            var exception = invocation.Exception?.InnerException ?? (Exception)new TaskCanceledException(invocation);
            var failure = await RecordFailureAsync(claim.State, exception, lifetime, timedOut: false).caf();
            return await DecideAfterFailureAsync(failure, exception, stopping).caf();
         }

         //If the handler's dependencies could not be bound, this throws. That is fatal to the endpoint, and the claim can be
         //recovered. The retry policy applies only when the consumer's handler itself fails.
         var result = (await invocation.caf())._assert().NotNull();
         await _runner.Journal.CompleteAsync(_input, claim.State, result, markedFailedUtc: null).caf();
         return new Outcome();
      }
      finally { await lifetime.DisposeAsync().caf(); }
   }

   async Task<Outcome> SettleTimeoutAsync(AttemptState startedAttempt, Task invocation, TommandHandlingAttemptLifetime lifetime, CancellationToken stopping)
   {
      var timeout = new TimeoutException($"Attempt {startedAttempt.Number} of tommand {_input.TessageId} exceeded its timeout of {_registration.HandlingAttemptTimeout}, and was cancelled. The endpoint waits for its handler to end before it starts a new attempt.");
      this.Log().Warning(timeout, timeout.Message);
      AttemptState failure;
      try { failure = await RecordFailureAsync(startedAttempt, timeout, lifetime, timedOut: true).caf(); }
      finally { await invocation.caf(ConfigureAwaitOptions.SuppressThrowing); }
      return await DecideAfterFailureAsync(failure, timeout, stopping).caf();
   }

   async Task<AttemptState> RecordFailureAsync(AttemptState startedAttempt, Exception exception, TommandHandlingAttemptLifetime lifetime, bool timedOut)
   {
      var failure = startedAttempt.WithFailure(HandlingFailure.FromException(exception), lifetime.Elapsed, lifetime.EndedUtc, timedOut);
      await _runner.Journal.RecordFailureAsync(_input.TessageId, startedAttempt, failure).caf();
      _runner.Administration.PublishTessageHandlingAttemptFailed(CreateFailureDescription(failure), exception);
      return failure;
   }

   internal async Task<Outcome> DecideAfterFailureAsync(AttemptState failure, Exception? originalException, CancellationToken stopping)
   {
      stopping.ThrowIfCancellationRequested();
      //The policy gets the original input, even if the failed handler changed its copy. The same input is available after a
      //restart.
      var tommand = _runner.ReadTommand(_input);
      var decision = _registration.Decide(tommand, failure.CreateFailedAttempt(tommand.Id));
      if(decision.Delay is {} delay)
      {
         var retry = failure.RetryAfter(delay);
         await _runner.Journal.RetryAsync(tommand.Id, failure, retry).caf();
         LogRetry($"Handling tommand {tommand.Id}, sent by endpoint {_sender}, failed. It is retried in {delay}. So far, {failure.FailedHandlingAttempts} handling attempts have failed, over a period of {failure.FailingDuration}.");
         return new Outcome(retry.RetryDueUtc);
      }

      var lastFailure = failure.LastFailure;
      var result = _registration.OnGivingUp(tommand, new GivingUpContext(lastFailure, _runner.Clock.TimeProvider))._assert().NotNull();
      var utc = _runner.Clock.UtcNowWithStoragePrecision;
      await _runner.Journal.CompleteAsync(_input, failure, result, utc).caf();
      LogMarkedFailed($"Marked tommand {tommand.Id}, sent by endpoint {_sender}, as failed: its retry policy gave up on it after {failure.FailedHandlingAttempts} failed handling attempts, over a period of {failure.FailingDuration}.");
      _runner.Administration.PublishTessageMarkedFailed(CreateFailureDescription(failure), utc, lastFailure);
      return new Outcome(terminalFailure: originalException ?? new InvalidOperationException(lastFailure.ToString()));

      //originalException is null when the decision is made after a restart, from the failure that the store recorded.
      void LogRetry(string message)
      {
         if(originalException != null) this.Log().Warning(originalException, message);
         else this.Log().Warning($"{message} The last attempt failed with {failure.LastFailure}");
      }

      void LogMarkedFailed(string message)
      {
         if(originalException != null) this.Log().Error(originalException, message);
         else this.Log().Error($"{message} The last attempt failed with {failure.LastFailure}");
      }
   }

   FailingTessage CreateFailureDescription(AttemptState failed) => new(_input.TessageId, _sender, _input.TessageTypeId.Type, _tommand, failed.FailedHandlingAttempts, failed.FailingDuration);
}
