using Compze.Tessaging.Administration;
using Compze.Tessaging.TessageBus._private.AtLeastOnce;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Threading.Tasks;
using Compze.Tessaging.Administration._private.Tevents;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging.Engine._private;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging.TessageBus._private.TessageHandling;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.TessagesInFlight;
using Compze.UnitOfWork;

namespace Compze.Tessaging.TessageBus._private.Inbox;

partial class Inbox
{
   partial class HandlerExecutionEngine
   {
      partial class Coordinator
      {
         // ReSharper disable once MemberCanBePrivate.Local False positive.
         internal class HandlerExecutionTask
         {
            internal readonly TransportTessage.Incoming TransportTessage;
            readonly Coordinator _coordinator;
            readonly Func<object, IUnitOfWorkResolver, CancellationToken, Task> _tessageTask;
            readonly ITaskRunner _taskRunner;
            readonly ITessageStorage _tessageStorage;
            readonly IScopeFactory _scopeFactory;
            readonly TessageHandlerExecutor _executor;
            readonly RetryPolicy _retryPolicy;
            readonly AdministrationTeventDispatcher _administrationTevents;
            readonly CancellationToken _stopping;

            readonly TimeSpan _transactionTimeout;
            readonly HandlingRetrySchedule _retrySchedule = new();

            HandlingFailureHistory _failureHistory;

            long _failingDurationStartTimestamp;

            DateTime _failureRecordedUtc;

            TimeSpan _accumulatedFailingDuration;

            TaskCompletionSource _partitionOffline = new(TaskCreationOptions.RunContinuationsAsynchronously);

            bool _isFinalHandlingAttempt;

            internal TessageHolderStep Step { get; } = new("waiting in the inbox ready queue");

            internal DateTime? EarliestHandlingTimeUtc { get; private set; }
            internal NonTransactionalTommandRegistration? NonTransactionalHandler { get; }
            internal TessageId TessageId { get; }

            internal EndpointId Sender { get; }

            internal HandlingOrderScope OrderScope { get; }

            public void Execute() => _taskRunner.Run($"Handling inbox tessage {TessageId}", ExecuteCoreAsync,
                                                     afterReportingFailure: () => _coordinator.StopDispatchingAfterFatalFailure(this));

            internal void OnPartitionOffline() => _partitionOffline.TrySetResult();

            internal void OnHeldOffline()
            {
               _accumulatedFailingDuration += _coordinator._clock.ElapsedSince(_failingDurationStartTimestamp);
               Step.StartStep("held outside the ready queue because its ordering partition is offline");
            }

            async Task ExecuteCoreAsync()
            {
               if(NonTransactionalHandler is {} registration)
               {
                  await RunNonTransactionalHandlingAttemptsAsync(registration).caf();
                  return;
               }
               _failingDurationStartTimestamp = _coordinator._clock.Timestamp();
               try
               {
                  await HandleTransactionallyWithRetriesAsync().caf();
               }
               catch(OperationCanceledException) when(_stopping.IsCancellationRequested)
               {
                  this.Log().Info($"Tessage {TessageId} is left unhandled, because the endpoint stopped while the tessage was being handled or was waiting to be retried. When the endpoint starts again, it enqueues the tessage before the tessages after it.");
                  _coordinator.OnLeftUnhandledAtStop(this);
               }
            }

            async Task RunNonTransactionalHandlingAttemptsAsync(NonTransactionalTommandRegistration registration)
            {
               var stopHandlingAttempts = _coordinator._stopNonTransactionalAttempts.Token;
               try
               {
                  while(true)
                  {
                     Step.StartStep("running its non-transactional handler");
                     var outcome = await _coordinator._tommandRunner!.ExecuteAsync(TransportTessage, Sender, registration, stopHandlingAttempts).caf();
                     if(outcome.RetryAt is not {} retryAt)
                     {
                        if(outcome.TerminalFailure is {} failure) _coordinator.OnFailed(this, failure);
                        else _coordinator.OnSucceeded(this);
                        return;
                     }

                     if(!OrderScope.IsOrdered)
                     {
                        EarliestHandlingTimeUtc = retryAt;
                        Step.StartStep("waiting for a scheduled retry");
                        _coordinator.ScheduleRetry(this);
                        return;
                     }

                     if(!await WaitForRetryAsync(() => retryAt - _coordinator.UtcNow).caf()) return;
                  }
               }
               catch(OperationCanceledException) when(stopHandlingAttempts.IsCancellationRequested || _stopping.IsCancellationRequested)
               {
                  _coordinator.OnLeftUnhandledAtStop(this);
               }
            }

            async Task HandleTransactionallyWithRetriesAsync()
            {
               if(FindDeserializationFailure() is {} deserializationFailure && _retryPolicy.GivesUpOnPermanentFailure)
               {
                  await MarkFailedOnFirstHandlingAttemptAsync(deserializationFailure).caf();
                  return;
               }

               while(true)
               {
                  _stopping.ThrowIfCancellationRequested();

                  if(await RunTransactionalHandlingAttemptAsync().caf() is not {} failure)
                  {
                     _coordinator.OnSucceeded(this);
                     return;
                  }

                  //A stop cancels handlers through their stopping token. Leave the tessage unhandled for recovery without recording a failed attempt.
                  _stopping.ThrowIfCancellationRequested();

                  if(!await TryRecordFailedHandlingAttemptAsync(failure).caf())
                  {
                     _coordinator.OnSucceeded(this);
                     return;
                  }

                  if(_isFinalHandlingAttempt || _retryPolicy.HasReachedRetryLimit(_failureHistory.FailingDuration))
                  {
                     await MarkFailedAsync(failure, $"{_failureHistory.FailedHandlingAttempts} handling attempts have failed, over a period of {_failureHistory.FailingDuration} (the endpoint's retry policy: {_retryPolicy})").caf();
                     return;
                  }

                  var delay = AdvanceRetryScheduleAndGetDelay(failure);
                  if(EarliestHandlingTimeUtc is {} earliest)
                  {
                     _accumulatedFailingDuration = delay;
                     //If the clock was set back during the failed handling attempt, even an immediate retry can be due before the
                     //originally scheduled time.
                     var retryAt = _failureRecordedUtc + delay;
                     EarliestHandlingTimeUtc = retryAt > earliest ? retryAt : earliest;
                     Step.StartStep("waiting for a scheduled retry");
                     _coordinator.ScheduleRetry(this);
                     return;
                  }
                  var failureRecordedAt = _failingDurationStartTimestamp;
                  if(!await WaitForRetryAsync(() => delay - _coordinator._clock.ElapsedSince(failureRecordedAt)).caf()) return;
               }
            }

            Exception? FindDeserializationFailure()
            {
               Step.StartStep("deserializing it");
               return TransportTessage.DeserializeAndCacheOrReturnFailure();
            }

            async Task MarkFailedOnFirstHandlingAttemptAsync(Exception permanentFailure)
            {
               if(!await TryRecordFailedHandlingAttemptAsync(permanentFailure).caf())
               {
                  _coordinator.OnSucceeded(this);
                  return;
               }

               await MarkFailedAsync(permanentFailure, "the endpoint cannot deserialize it, and a retry cannot fix this").caf();
            }

            async Task<Exception?> RunTransactionalHandlingAttemptAsync()
            {
               var claimed = true;
               try
               {
                  Step.StartStep("starting the unit of work that handles it");
                  //This must be a unit of work and not only a transaction. Components that the handler uses may look up the unit
                  //of work from the transaction alone, as the taggregate stores do, and must find this one.
                  await _scopeFactory.ExecuteUnitOfWorkAsync(async unitOfWork =>
                  {
                     //The claim is part of the handling transaction, so the claim and the handler's work commit or roll back
                     //together. A second execution of the same tessage, whatever caused it, ends here before any handler runs.
                     Step.StartStep("claiming it for handling");
                     if(!await _tessageStorage.TryClaimForHandlingAsync(TransportTessage, _stopping).caf())
                     {
                        claimed = false;
                        return;
                     }
                     //The delete is provisional until the handler's transaction commits. Do the cancellable SQL
                     //before entering the handler: a handler that completes despite forced stop can still commit its work.
                     Step.StartStep("deleting the handled tessage in the handling transaction");
                     await _tessageStorage.DeleteHandledAsync(TransportTessage, _stopping).caf();
                     _stopping.ThrowIfCancellationRequested();
                     Step.StartStep("running its handlers");
                     await _tessageTask(TransportTessage.GetOrDeserializeTessage(), unitOfWork, _stopping).caf();
                     Step.StartStep("committing the unit of work that handled it");
                  }, _transactionTimeout).caf();
               }
#pragma warning disable CA1031 //HandlerExecutionTask.HandleTransactionallyWithRetriesAsync retries or marks the tessage failed for any exception.
               catch(Exception exception)
#pragma warning restore CA1031
               {
                  return exception;
               }

               if(claimed) this.Log().Debug($"Transactional tessage {TessageId} completed successfully");
               else this.Log().Info($"Skipping tessage {TessageId}: its handling already finished.");
               return null;
            }

            async Task<bool> TryRecordFailedHandlingAttemptAsync(Exception failure)
            {
               var updatedHistory = _failureHistory.WithFailedHandlingAttempt(_failureHistory.FailingDuration + _accumulatedFailingDuration + _coordinator._clock.ElapsedSince(_failingDurationStartTimestamp));
               var details = HandlingFailure.FromException(failure);
               _stopping.ThrowIfCancellationRequested();
               Step.StartStep("recording a failed handling attempt");
               if(!await _tessageStorage.TryRecordFailedHandlingAttemptAsync(TransportTessage, details, updatedHistory.FailingDuration, _stopping).caf()) return false;

               _failureHistory = updatedHistory;
               _accumulatedFailingDuration = TimeSpan.Zero;
               _failingDurationStartTimestamp = _coordinator._clock.Timestamp();
               _failureRecordedUtc = _coordinator.UtcNow;
               _coordinator.OnHandlingAttemptFailed(this, failure);
               _administrationTevents.PublishTessageHandlingAttemptFailed(AsFailingTessage(), failure);
               return true;
            }

            TimeSpan AdvanceRetryScheduleAndGetDelay(Exception failure)
            {
               var delay = _retrySchedule.RecordFailureAndGetRetryDelay();
               if(_retryPolicy.GetRemainingRetryDuration(_failureHistory.FailingDuration) is {} timeLeft && timeLeft <= delay)
               {
                  delay = timeLeft;
                  _isFinalHandlingAttempt = true;
               }

               this.Log().Warning(failure, $"Handling tessage {TessageId}, sent by endpoint {Sender}, failed. It is retried in {delay}. So far, {_failureHistory.FailedHandlingAttempts} handling attempts have failed, over a period of {_failureHistory.FailingDuration} (the endpoint's retry policy: {_retryPolicy}).");
               return delay;
            }

            async Task<bool> WaitForRetryAsync(Func<TimeSpan> getTimeLeft)
            {
               //An immediate retry retains the current handling slot.
               if(getTimeLeft() <= TimeSpan.Zero) return !_coordinator.TryHoldOffline(this);

               _partitionOffline = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
               //Start the delay before releasing capacity so another handling attempt cannot postpone the retry.
               var retryDelay = _coordinator._clock.DelayAsync(getTimeLeft, _stopping);
               if(!_coordinator.TryStartRetryDelay(this)) return false;

               Step.StartStep("waiting to be retried");
               await Task.WhenAny(retryDelay, _partitionOffline.Task).caf();
               _stopping.ThrowIfCancellationRequested();
               if(!_coordinator.TryMarkRetryDue(this)) return false;

               Step.StartStep("waiting for a handling slot to retry");
               return await _coordinator.WaitForCapacityAndStartRetryAsync(this).caf();
            }

            Task MarkFailedAsync(Exception lastFailure, string reason)
            {
               Step.StartStep("waiting for its turn to be marked failed");
               return _coordinator.MarkFailedExclusivelyAsync(async () =>
               {
                  Step.StartStep("marking it as failed");
                  var markedFailedUtc = await _tessageStorage.MarkAsFailedAsync(TransportTessage, _stopping).caf();
                  this.Log().Error(lastFailure, $"Marked tessage {TessageId}, sent by endpoint {Sender}, as failed: {reason}. It is not handled again until it is retried. The endpoint continues with the tessages queued after it.");
                  _coordinator.OnFailed(this, lastFailure);
                  _administrationTevents.PublishTessageMarkedFailed(AsFailingTessage(), markedFailedUtc, lastFailure);
               });
            }

            FailingTessage AsFailingTessage() =>
               new(TessageId, Sender, TransportTessage.TessageTypeId.Type, TransportTessage.DeserializedApplicationTessage, _failureHistory.FailedHandlingAttempts, _failureHistory.FailingDuration);

            internal HandlerExecutionTask(TransportTessage.Incoming transportTessage, EndpointId sender, HandlingFailureHistory failureHistory, InboxHandlingChoices inboxHandling, HandlingOrderScope orderScope, Coordinator coordinator, ITaskRunner taskRunner, ITessageStorage tessageStorage, IScopeFactory scopeFactory, TessageHandlerExecutor executor, RetryPolicy retryPolicy, AdministrationTeventDispatcher administrationTevents, NonTransactionalTommandRegistration? nonTransactionalHandler, CancellationToken stopping)
            {
               TessageId = transportTessage.TessageId;
               TransportTessage = transportTessage;
               Sender = sender;
               NonTransactionalHandler = nonTransactionalHandler;
               OrderScope = orderScope;
               _transactionTimeout = inboxHandling.TransactionTimeout;
               _failureHistory = failureHistory;
               _coordinator = coordinator;
               _taskRunner = taskRunner;
               _tessageStorage = tessageStorage;
               _scopeFactory = scopeFactory;
               _executor = executor;
               _retryPolicy = retryPolicy;
               _administrationTevents = administrationTevents;
               _stopping = stopping;
               if(transportTessage.TessageTypeId.Type == typeof(ScheduledTeventPublication))
               {
                  EarliestHandlingTimeUtc = ((ScheduledTeventPublication)transportTessage.GetOrDeserializeTessage()).EarliestHandlingTimeUtc;
                  _tessageTask = (publication, unitOfWork, cancellationToken) => ((ScheduledTeventPublication)publication).PublishAsync(unitOfWork, cancellationToken);
               }
               else _tessageTask = CreateTessageTask();
            }

            //Refactor: Switching should not be necessary. See also inbox.
            Func<object, IUnitOfWorkResolver, CancellationToken, Task> CreateTessageTask() =>
               TransportTessage.TessageTypeEnum switch
               {
                  //A tevent is sent together with its wrapper, so PublisherTevent.WrapIfNeeded returns a received tevent
                  //unchanged.
                  TransportTessageType.ExactlyOnceTevent  => (tessage, unitOfWork, cancellationToken) => _executor.ExecuteTeventHandlersAsync(PublisherTevent.WrapIfNeeded((ITevent)tessage), unitOfWork, cancellationToken),
                  TransportTessageType.ExactlyOnceTommand => (tessage, unitOfWork, cancellationToken) => _executor.ExecuteTommandHandlerAsync((IExactlyOnceTommand)tessage, unitOfWork, cancellationToken),
                  TransportTessageType.BestEffortTevent => throw new ArgumentOutOfRangeException(),
                  _                                     => throw new ArgumentOutOfRangeException()
               };
         }
      }
   }
}
