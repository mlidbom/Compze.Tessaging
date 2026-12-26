using Compze.Internals.Logging;
using Compze.Threading.Tasks;
using Compze.Tessaging.Administration;
using Compze.Tessaging.Administration._private.Tevents;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageBus.AtLeastOnce;
using Compze.Tessaging.TessageBus._internal.AtLeastOnce;
using Compze.Tessaging.TessageBus._private.TessageHandling;
using Compze.Tessaging._private.Transport;
using Outcome = Compze.Tessaging.TessageBus._private.AtLeastOnce.NonTransactionalTommandRunner.Outcome;

namespace Compze.Tessaging.TessageBus._private.AtLeastOnce;

sealed class NonTransactionalTommandDeserializationFailure
{
   readonly NonTransactionalTommandRunner _runner;
   readonly TransportTessage.Incoming _input;
   readonly EndpointId _sender;
   readonly NonTransactionalTommandRegistration _registration;
   readonly Exception _deserializationException;

   internal NonTransactionalTommandDeserializationFailure(NonTransactionalTommandRunner runner, TransportTessage.Incoming input, EndpointId sender,
                                                       NonTransactionalTommandRegistration registration, Exception deserializationException)
   {
      _runner = runner;
      _input = input;
      _sender = sender;
      _registration = registration;
      _deserializationException = deserializationException;
   }

   internal async Task<Outcome> SettleAsync(AttemptState claimed, CancellationToken stopping)
   {
      var failed = claimed.Phase == Phase.AwaitingPolicy ? claimed : await RecordFailedHandlingAttemptAsync(claimed).caf();
      stopping.ThrowIfCancellationRequested();
      return _registration.GivesUpOnPermanentFailure
                ? await MarkFailedAsync(failed).caf()
                : await ScheduleRetryAsync(failed).caf();
   }

   async Task<AttemptState> RecordFailedHandlingAttemptAsync(AttemptState startedAttempt)
   {
      var failed = startedAttempt.WithFailure(HandlingFailure.FromException(_deserializationException), TimeSpan.Zero, _runner.Clock.UtcNow, timedOut: false);
      await _runner.Journal.RecordFailureAsync(_input.TessageId, startedAttempt, failed).caf();
      _runner.Administration.PublishTessageHandlingAttemptFailed(CreateFailureDescription(failed), _deserializationException);
      return failed;
   }

   async Task<Outcome> MarkFailedAsync(AttemptState failed)
   {
      var markedFailedUtc = _runner.Clock.UtcNowWithStoragePrecision;
      await _runner.Journal.CompleteAsync(_input, failed, new TommandHandlerResult(), markedFailedUtc).caf();
      this.Log().Error(_deserializationException, $"Marked tommand {_input.TessageId}, sent by endpoint {_sender}, as failed: the endpoint cannot deserialize it, and a retry cannot fix this.");
      _runner.Administration.PublishTessageMarkedFailed(CreateFailureDescription(failed), markedFailedUtc, failed.LastFailure);
      return new Outcome(terminalFailure: _deserializationException);
   }

   async Task<Outcome> ScheduleRetryAsync(AttemptState failed)
   {
      var retry = failed.RetryAfter(HandlingRetrySchedule.GetRetryDelay(failed.FailedHandlingAttempts));
      await _runner.Journal.RetryAsync(_input.TessageId, failed, retry).caf();
      this.Log().Warning(_deserializationException, $"Tommand {_input.TessageId}, sent by endpoint {_sender}, cannot be deserialized. It is retried at {retry.RetryDueUtc:O}. So far, {failed.FailedHandlingAttempts} handling attempts have failed.");
      return new Outcome(retry.RetryDueUtc);
   }

   FailingTessage CreateFailureDescription(AttemptState failed) => new(_input.TessageId, _sender, _input.TessageTypeId.Type, applicationTessage: null, failed.FailedHandlingAttempts, failed.FailingDuration);
}
