using System.Transactions;
using Compze.Threading;
using Compze.Threading.Tasks;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.Tessaging.TessageBus._private.AtLeastOnce;
using Compze.Tessaging.TessageTypes;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Tessaging.Administration._private.Tevents;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging.Engine._private;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Threading.ResourceAccess;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.TessageBus._private.Inbox;

partial class Inbox
{
   partial class HandlerExecutionEngine
   {
      //refactor: Consider moving all tessage type specific responsibilities into the tessage class or other class. Probably create more subtypes so that no type checking is required. See also inbox.
      // ReSharper disable once ArrangeTypeMemberModifiers The engine exposes Coordinator.SelfSendAdmission, so the nested coordinator must be internal.
      internal partial class Coordinator(ITessagesInFlightTracker tessagesInFlightTracker, ITaskRunner taskRunner, ITessageStorage tessageStorage, IScopeFactory scopeFactory, TessageHandlerExecutor executor, TessageHandlerMap handlerMap, OrderingPartitioner orderingPartitioner, RetryPolicy retryPolicy, AdministrationTeventDispatcher administrationTevents, EndpointId endpointId, InboxClock clock) : IDisposable
      {
         readonly ITaskRunner _taskRunner = taskRunner;
         readonly TessageHandlerMap _handlerMap = handlerMap;
         readonly OrderingPartitioner _orderingPartitioner = orderingPartitioner;
         readonly ITessageStorage _tessageStorage = tessageStorage;
         readonly IScopeFactory _scopeFactory = scopeFactory;
         readonly TessageHandlerExecutor _executor = executor;
         readonly RetryPolicy _retryPolicy = retryPolicy;
         readonly AdministrationTeventDispatcher _administrationTevents = administrationTevents;
         readonly EndpointId _endpointId = endpointId;
         readonly IAwaitableThreadShared<CoordinatorState> _implementation = IAwaitableThreadShared.New(new CoordinatorState(tessagesInFlightTracker, endpointId, clock, handlerMap.NonTransactionalRegistrations));

         readonly CancellationTokenSource _stopping = new();

         readonly InboxClock _clock = clock;

         internal DateTime UtcNow => _clock.UtcNow;

         NonTransactionalTommandRunner? _tommandRunner;
         readonly CancellationTokenSource _stopNonTransactionalAttempts = new();
         Task _attemptCancellation = Task.CompletedTask;
         internal async Task OpenTommandRunnerAsync(CancellationToken stopping)
         {
            if(!_handlerMap.HasNonTransactionalHandlers) return;
            var scope = _scopeFactory.BeginScope();
            await using var _ = scope.caf();
            _tommandRunner = scope.Resolver.Resolve<NonTransactionalTommandRunner>();
            await _tommandRunner.OpenAsync(stopping).caf();
         }

         internal Task CloseTommandRunnerAfterWorkEndedAsync() => _tommandRunner?.CloseAfterWorkEndedAsync() ?? Task.CompletedTask;

         internal bool IsStopping => _stopping.IsCancellationRequested;

         internal HandlerExecutionTask AwaitNextDispatch()
         {
            while(true)
            {
               HandlerExecutionTask? ready = null;
               //The alarm on Coordinator.DelayedWorkQueue moves due work to the ready queue.
               _implementation.UpdateWhen(
                  it => (ready = it.FindFirstDispatchableTessage()) != null,
                  it =>
                  {
                     it.EnqueueDueWork();
                     if(!it.TryDispatchDueTessage(ready!)) ready = null;
                  },
                  _stopping.Token, WaitTimeout.Infinite);
               if(ready != null) return ready;
            }
         }

         internal async Task DrainAndStopAsync(CancellationToken cancellationToken)
         {
            _implementation.Update(implementation => implementation.StopEnqueuingSelfSends());
            try { await _implementation.AwaitAsync(implementation => implementation.IsDrained, cancellationToken).caf(); }
            catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {}
            await StopAsync().caf();
            await _attemptCancellation.caf();
         }

         Task? _notifyingHandlers;
         Task StopDispatchingAsync() => _implementation.Update(implementation =>
         {
            implementation.StopDispatching();
            return _notifyingHandlers ??= _stopping.CancelAsync();
         });

         void StopDispatchingAfterFatalFailure(HandlerExecutionTask execution)
         {
            _ = StopDispatchingAsync(); //StopAsync waits for the cancellation callbacks.
            _implementation.Update(it => it.EndExecutionAfterFatalFailure(execution));
         }

         internal async Task StopAsync()
         {
            try { await StopDispatchingAsync().caf(); }
            finally { await _implementation.AwaitAsync(implementation => implementation.ExecutingCount == 0 && !implementation.IsFailureStatusChanging).caf(); }
         }

         internal CancellationTokenRegistration RegisterHandlingStopOnCancellation(CancellationToken token)
         {
            _implementation.Update(it =>
            {
               it.StopNonTransactionalHandlingAttempts();
               _attemptCancellation = _stopNonTransactionalAttempts.CancelAsync();
            });
            return token.Register(() => _ = StopDispatchingAsync());
         }

         internal void EnqueueTessageTask(TransportTessage.Incoming tessage, EndpointId sender, HandlingFailureHistory failureHistory)
         {
            this.Log().Debug($"Enqueueing {tessage.TessageTypeEnum} tessage {tessage.TessageId}");
            //Determine the ordering partition before taking the lock. This deserializes the tessage and calls consumer code.
            var execution = CreateHandlerExecutionTask(tessage, sender, failureHistory);
            _implementation.Update(implementation => implementation.EnqueueForHandling(execution));
         }

         internal void OpenSelfSendAdmission() => _implementation.Update(implementation => implementation.OpenSelfSendAdmission());

         internal void StartHandling() => _implementation.Update(implementation => implementation.StartHandling());

         internal SelfSendAdmission StartSelfSendAdmission(string tessageDescription, Transaction senderTransaction)
         {
            var admission = new SelfSendAdmission(this, tessageDescription);
            _implementation.Update(implementation => implementation.StartSelfSendAdmission(admission));
            admission.RegisterTransactionCompletion(senderTransaction);
            return admission;
         }

         internal async Task CloseSelfSendAdmissionAsync(Action<IReadOnlyList<string>> reportPendingUnitsOfWork)
         {
            var pendingUnitsOfWork = _implementation.Update(implementation =>
            {
               implementation.CloseSelfSendAdmission();
               return implementation.GetPendingUnitsOfWork();
            });
            if(pendingUnitsOfWork.Count != 0) reportPendingUnitsOfWork(pendingUnitsOfWork);
            await _implementation.AwaitAsync(implementation => !implementation.IsFailureStatusChanging && implementation.PendingSelfSendAdmissionCount == 0).caf();
         }

         internal async Task MarkFailedExclusivelyAsync(Func<Task> markFailed)
         {
            await _implementation.UpdateWhenAsync(implementation => !implementation.IsFailureStatusChanging, implementation =>
            {
               _stopping.Token.ThrowIfCancellationRequested();
               implementation.StartFailureStatusChange();
            }, _stopping.Token).caf();
            try
            {
               await markFailed().caf();
            }
            finally
            {
               _implementation.Update(implementation => implementation.EndFailureStatusChange());
            }
         }

         internal async Task RetryExclusivelyAsync(TessageId tessageId, Func<CancellationToken, Task> retry, CancellationToken cancellationToken)
         {
            using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token, cancellationToken);
            if(!await _implementation.UpdateWhenAsync(implementation => !implementation.IsFailureStatusChanging, implementation => implementation.TryStartRetry(tessageId), linkedCancellation.Token).caf())
               return;

            try
            {
               await retry(linkedCancellation.Token).caf();
            }
            finally
            {
               _implementation.Update(implementation => implementation.EndFailureStatusChange());
            }
         }

         internal void EnqueueRetriedTessageTask(TransportTessage.Incoming tessage, EndpointId sender, HandlingFailureHistory failureHistory)
         {
            this.Log().Debug($"Enqueueing retried {tessage.TessageTypeEnum} tessage {tessage.TessageId}");
            State.Assert(failureHistory.FailingDuration == TimeSpan.Zero, $"Retried tessage {tessage.TessageId} was enqueued with a failing duration of {failureHistory.FailingDuration}. It must be zero, because the retry policy starts again when a failed tessage is retried.");
            var execution = CreateHandlerExecutionTask(tessage, sender, failureHistory);
            _implementation.Update(implementation => implementation.EnqueueForHandling(execution));
         }

         HandlerExecutionTask CreateHandlerExecutionTask(TransportTessage.Incoming tessage, EndpointId sender, HandlingFailureHistory failureHistory)
         {
            var type = tessage.TessageTypeId.Type;
            var registration = _handlerMap.FindNonTransactionalTommandRegistration(type);
            State.Assert(!typeof(IAtLeastOnceTommand).IsAssignableFrom(type) || typeof(IExactlyOnceTommand).IsAssignableFrom(type) || registration != null,
                         $"Endpoint {_endpointId} must handle a tommand of the type {type}, but has no nontransactional handler registered for it. Register the handler again, and restart the endpoint with the same database.");
            var inboxHandling = GetInboxHandlingChoices(tessage);
            return new HandlerExecutionTask(tessage, sender, failureHistory, inboxHandling, GetHandlingOrderScope(tessage, registration, inboxHandling), this, _taskRunner, _tessageStorage,
               _scopeFactory, _executor, _retryPolicy, _administrationTevents, registration, _stopping.Token);
         }

         HandlingOrderScope GetHandlingOrderScope(TransportTessage.Incoming tessage, NonTransactionalTommandRegistration? registration, InboxHandlingChoices inboxHandling) =>
            registration != null ? _orderingPartitioner.GetHandlingOrderScope(tessage, defaultScope: HandlingOrderScope.Unordered)
            : inboxHandling.Order == HandlingOrder.Ordered ? _orderingPartitioner.GetHandlingOrderScope(tessage, defaultScope: HandlingOrderScope.EndpointWide)
            : HandlingOrderScope.Unordered;

         //Refactor: Switching should not be necessary. See also inbox.
         InboxHandlingChoices GetInboxHandlingChoices(TransportTessage.Incoming tessage) =>
            tessage.TessageTypeId.Type == typeof(ScheduledTeventPublication)
               ? InboxHandlingChoices.Create(HandlingOrder.Unordered, transactionTimeout: null)
               : tessage.TessageTypeEnum switch
            {
               TransportTessageType.ExactlyOnceTevent  => _handlerMap.GetTeventInboxHandling(tessage.TessageTypeId.Type),
               TransportTessageType.ExactlyOnceTommand => _handlerMap.GetTommandInboxHandling(tessage.TessageTypeId.Type),
               TransportTessageType.BestEffortTevent => throw new ArgumentOutOfRangeException(nameof(tessage), "The inbox handles no best-effort tevent."),
               _                                     => throw new ArgumentOutOfRangeException(nameof(tessage))
            };

         void OnSucceeded(HandlerExecutionTask queuedTessageInformation) => _implementation.Update(implementation => implementation.OnSucceeded(queuedTessageInformation));

         void OnFailed(HandlerExecutionTask queuedTessageInformation, Exception exception) => _implementation.Update(implementation => implementation.OnFailed(queuedTessageInformation, exception));

         void OnLeftUnhandledAtStop(HandlerExecutionTask queuedTessageInformation) => _implementation.Update(implementation => implementation.OnLeftUnhandledAtStop(queuedTessageInformation));

         void OnHandlingAttemptFailed(HandlerExecutionTask queuedTessageInformation, Exception exception) => _implementation.Update(implementation => implementation.OnHandlingAttemptFailed(queuedTessageInformation, exception));

         void ScheduleRetry(HandlerExecutionTask execution)
            => _implementation.Update(it => it.ScheduleRetry(execution));

         bool TryHoldOffline(HandlerExecutionTask executing) => _implementation.Update(implementation => implementation.TryHoldOffline(executing));

         bool TryStartRetryDelay(HandlerExecutionTask executing) => _implementation.Update(implementation => implementation.TryStartRetryDelay(executing));

         bool TryMarkRetryDue(HandlerExecutionTask executing) => _implementation.Update(implementation => implementation.TryMarkRetryDue(executing));

         async Task<bool> WaitForCapacityAndStartRetryAsync(HandlerExecutionTask executing) =>
            await _implementation.UpdateWhenAsync(implementation => implementation.HasCapacityFor(executing) || implementation.IsPartitionOffline(executing),
                                                  implementation => implementation.TryStartNextHandlingAttempt(executing), _stopping.Token).caf();

         internal void TakeOffline(OrderingPartitionId partition) => _implementation.Update(implementation => implementation.TakeOffline(partition));

         internal void BringOnline(OrderingPartitionId partition) => _implementation.Update(implementation => implementation.BringOnline(partition));

         internal void StartClock() => _implementation.Update(it => it.StartDelayedWorkQueue(WakeForDueWork));

         void WakeForDueWork() => _implementation.Update(it => it.EnqueueDueWork());

         public void Dispose()
         {
            _implementation.Update(it => it.Dispose());
            _stopNonTransactionalAttempts.Dispose();
            _stopping.Dispose();
         }

         public class CoordinatorState : IDisposable
         {
            const int MaxConcurrentTransactionalHandlingAttempts = 20;
            readonly ITessagesInFlightTracker _tessagesInFlightTracker;
            readonly EndpointId _endpointId;
            readonly DelayedWorkQueue _delayedWorkQueue;

            readonly ReadyQueue _readyQueue;

            readonly Dictionary<HandlerExecutionTask, ExecutionState> _executing = [];
            bool _dispatchingStopped;

            readonly HandlingAttemptCapacity _transactionalCapacity = new(MaxConcurrentTransactionalHandlingAttempts);
            readonly IReadOnlyDictionary<NonTransactionalTommandRegistration, HandlingAttemptCapacity> _capacityByRegistration;

            readonly Func<HandlerExecutionTask, bool> _canStartHandling;

            internal CoordinatorState(ITessagesInFlightTracker tessagesInFlightTracker, EndpointId endpointId, InboxClock clock, IReadOnlyCollection<NonTransactionalTommandRegistration> nonTransactionalRegistrations)
            {
               _tessagesInFlightTracker = tessagesInFlightTracker;
               _endpointId = endpointId;
               _delayedWorkQueue = new DelayedWorkQueue(clock);
               _readyQueue = new ReadyQueue(onHeldOffline: it => _tessagesInFlightTracker.HandlingEnded(it.TransportTessage, _endpointId, exception: null),
                                onRequeued: it =>
                                {
                                   it.Step.StartStep("waiting in the inbox ready queue after its ordering partition came online");
                                   _tessagesInFlightTracker.EnqueuedForHandling(it.TransportTessage, _endpointId, it.Step);
                                });
               _capacityByRegistration = nonTransactionalRegistrations.ToDictionary(it => it, it => new HandlingAttemptCapacity(it.MaximumConcurrentHandlingAttempts));
               _canStartHandling = CanStartHandling;
            }

            internal void TakeOffline(OrderingPartitionId partition)
            {
               _readyQueue.TakeOffline(partition);
               foreach(var (executing, executionState) in _executing)
                  if(executionState == ExecutionState.WaitingForRetry && executing.OrderScope.OrderingPartition == partition) executing.OnPartitionOffline();
            }

            internal void BringOnline(OrderingPartitionId partition) => _readyQueue.BringOnline(partition);

            internal bool TryHoldOffline(HandlerExecutionTask executing)
            {
               if(!_readyQueue.IsPartitionOffline(executing)) return false;

               RemoveFromExecuting(executing);
               executing.OnHeldOffline();
               _readyQueue.HoldInterruptedTessageOffline(executing);
               return true;
            }

            internal void StopNonTransactionalHandlingAttempts()
            {
               foreach(var capacity in _capacityByRegistration.Values) capacity.Stop();
            }

            HandlingAttemptCapacity GetCapacity(HandlerExecutionTask execution) =>
               execution.NonTransactionalHandler is {} registration ? _capacityByRegistration[registration] : _transactionalCapacity;

            internal bool HasCapacityFor(HandlerExecutionTask execution) => GetCapacity(execution).HasCapacity;

            internal bool IsPartitionOffline(HandlerExecutionTask tessage) => _readyQueue.IsPartitionOffline(tessage);

            bool CanStartHandling(HandlerExecutionTask queuedTessage) => GetCapacity(queuedTessage).CanDispatchFromReadyQueue;

            bool IsHandlingIdle => _transactionalCapacity.IsIdle && _capacityByRegistration.Values.All(it => it.IsIdle);

            SelfSendAdmissionState _selfSendAdmissionState = SelfSendAdmissionState.NotYetOpen;
            bool _isSelfSendEnqueuingEnabled = true;

            readonly HashSet<SelfSendAdmission> _pendingSelfSendAdmissions = [];

            internal int PendingSelfSendAdmissionCount => _pendingSelfSendAdmissions.Count;

            internal bool CanEnqueueSelfSends => _isSelfSendEnqueuingEnabled && !_dispatchingStopped;

            internal bool IsDrained => !_hasHandlingStarted
                                    || IsHandlingIdle && _readyQueue.IsDispatchBlockedUntilExecutionEnds(HasCapacityFor);

            bool _hasHandlingStarted;
            internal int WaitingCount => _readyQueue.Count;
            internal int ExecutingCount => _executing.Count;

            internal bool TryDispatchDueTessage(HandlerExecutionTask ready)
            {
               //The clock may have moved backwards while a ready publication waited for a handling slot.
               if(_delayedWorkQueue.TryPostpone(ready))
               {
                  _readyQueue.Withdraw(ready);
                  _tessagesInFlightTracker.HandlingEnded(ready.TransportTessage, _endpointId, exception: null);
                  return false;
               }

               OnDispatching(ready);
               return true;
            }

            internal HandlerExecutionTask? FindFirstDispatchableTessage() =>
               !_hasHandlingStarted || _dispatchingStopped ? null : _readyQueue.FindFirstDispatchable(_canStartHandling);

            internal void EnqueueForHandling(HandlerExecutionTask tessage)
            {
               if(!_delayedWorkQueue.TryPostpone(tessage)) EnqueueReady(tessage);
            }

            void EnqueueReady(HandlerExecutionTask execution)
            {
               _tessagesInFlightTracker.EnqueuedForHandling(execution.TransportTessage, _endpointId, execution.Step);
               _readyQueue.Enqueue(execution);
            }

            internal void StartDelayedWorkQueue(Action wakeForDueWork)
            {
               _delayedWorkQueue.Start(wakeForDueWork);
               EnqueueDueWork();
            }

            public void Dispose() => _delayedWorkQueue.Dispose();

            internal void EnqueueDueWork()
            {
               if(CanEnqueueSelfSends) _delayedWorkQueue.ReleaseDueWork(EnqueueReady);
            }

            internal void ScheduleRetry(HandlerExecutionTask execution)
            {
               StopExecuting(execution);
               if(_delayedWorkQueue.TryPostpone(execution))
                  _tessagesInFlightTracker.HandlingEnded(execution.TransportTessage, _endpointId, exception: null);
               else
                  _readyQueue.Enqueue(execution); //A tessage that is retried immediately remains in flight.
            }

            internal void EnqueuePendingSenderCommit(HandlerExecutionTask execution) => _readyQueue.EnqueuePendingSenderCommit(execution);

            internal void StopDispatching() => _dispatchingStopped = true;

            internal void StopEnqueuingSelfSends() => _isSelfSendEnqueuingEnabled = false;

            internal void OpenSelfSendAdmission()
            {
               State.Assert(_selfSendAdmissionState == SelfSendAdmissionState.NotYetOpen);
               _selfSendAdmissionState = SelfSendAdmissionState.Open;
            }

            internal void StartHandling()
            {
               State.Assert(_selfSendAdmissionState == SelfSendAdmissionState.Open,
                            $"Handling can start only while the endpoint admits tessages that it sends to itself, which is after recovery and before its stop. The current state of that admission is {_selfSendAdmissionState}.");
               _hasHandlingStarted = true;
            }

            internal void StartSelfSendAdmission(SelfSendAdmission admission)
            {
               State.Assert(_selfSendAdmissionState != SelfSendAdmissionState.NotYetOpen,
                            () => "The endpoint sent a tommand to itself before it had started. Its inbox must first enqueue the older tessages that have not been handled. Send the tommand after the endpoint has started.");
               State.Assert(_selfSendAdmissionState != SelfSendAdmissionState.Closed,
                            () => "The endpoint sent a tommand to itself after it had stopped. Another process may already own its inbox. Send the tommand before you stop the endpoint.");
               _pendingSelfSendAdmissions.Add(admission);
            }

            internal void CloseSelfSendAdmission() => _selfSendAdmissionState = SelfSendAdmissionState.Closed;

            internal IReadOnlyList<string> GetPendingUnitsOfWork() =>
            [
               .._pendingSelfSendAdmissions.Select(it => $"one that sent the endpoint {it.TessageDescription}"),
               ..IsFailureStatusChanging ? ["an administrative retry of a tessage marked failed"] : Array.Empty<string>()
            ];

            internal bool IsFailureStatusChanging { get; private set; }

            internal void StartFailureStatusChange()
            {
               State.Assert(!IsFailureStatusChanging);
               IsFailureStatusChanging = true;
            }

            internal bool TryStartRetry(TessageId tessageId)
            {
               State.Assert(_selfSendAdmissionState != SelfSendAdmissionState.NotYetOpen,
                            () => "A failed tessage was retried before the endpoint had started. Its inbox must first enqueue the older tessages that have not been handled. Retry the tessage after the endpoint has started.");
               State.Assert(_selfSendAdmissionState != SelfSendAdmissionState.Closed,
                            () => "A failed tessage was retried after the endpoint had stopped. Another process may already own its inbox. Retry the tessage in the process that runs the endpoint.");
               if(Contains(tessageId)) return false;

               StartFailureStatusChange();
               return true;
            }

            bool Contains(TessageId tessageId) => _readyQueue.Contains(tessageId) || _executing.Keys.Any(it => it.TessageId == tessageId);

            internal void EndFailureStatusChange() => IsFailureStatusChanging = false;

            internal void OnSelfSendCommitted(SelfSendAdmission admission, HandlerExecutionTask? execution)
            {
               State.Assert(_pendingSelfSendAdmissions.Remove(admission));
               if(execution == null) return;
               if(_delayedWorkQueue.TryPostpone(execution))
                  _readyQueue.Withdraw(execution);
               else
               {
                  _tessagesInFlightTracker.EnqueuedForHandling(execution.TransportTessage, _endpointId, execution.Step);
                  _readyQueue.OnSenderCommitted(execution);
               }
            }

            internal void OnSelfSendWithdrawn(SelfSendAdmission admission, HandlerExecutionTask? execution)
            {
               State.Assert(_pendingSelfSendAdmissions.Remove(admission));
               if(execution != null) _readyQueue.Withdraw(execution);
            }

            enum SelfSendAdmissionState
            {
               NotYetOpen,
               Open,
               Closed
            }

            internal void OnHandlingAttemptFailed(HandlerExecutionTask executing, Exception exception) => _tessagesInFlightTracker.HandlingAttemptFailed(executing.TransportTessage, _endpointId, exception);

            internal bool TryStartRetryDelay(HandlerExecutionTask executing)
            {
               if(TryHoldOffline(executing)) return false;

               ChangeExecutionState(executing, from: ExecutionState.Handling, to: ExecutionState.WaitingForRetry);
               GetCapacity(executing).OnHandlingAttemptEnded();
               return true;
            }

            internal bool TryMarkRetryDue(HandlerExecutionTask executing)
            {
               if(TryHoldOffline(executing)) return false;

               ChangeExecutionState(executing, from: ExecutionState.WaitingForRetry, to: ExecutionState.RetryDue);
               GetCapacity(executing).OnRetryDue();
               return true;
            }

            internal bool TryStartNextHandlingAttempt(HandlerExecutionTask executing)
            {
               if(TryHoldOffline(executing)) return false;

               ChangeExecutionState(executing, from: ExecutionState.RetryDue, to: ExecutionState.Handling);
               GetCapacity(executing).OnRetryStarted();
               return true;
            }

            void ChangeExecutionState(HandlerExecutionTask executing, ExecutionState from, ExecutionState to)
            {
               State.Assert(_executing[executing] == from, $"The state of tessage {executing.TessageId} cannot change from {from} to {to}, because it is {_executing[executing]}.");
               _executing[executing] = to;
            }

            internal void OnSucceeded(HandlerExecutionTask queuedTessageInformation) => CompleteExecution(queuedTessageInformation, exception: null);

            internal void OnFailed(HandlerExecutionTask queuedTessageInformation, Exception exception) => CompleteExecution(queuedTessageInformation, exception);

            internal void OnLeftUnhandledAtStop(HandlerExecutionTask executing)
            {
               RemoveFromExecuting(executing);
               _readyQueue.AssertBlockedOnStop(executing);
            }

            internal void EndExecutionAfterFatalFailure(HandlerExecutionTask execution)
            {
               //Publishing the last administration tevent can throw after OnFailed has already ended the execution.
               if(_executing.ContainsKey(execution)) StopExecuting(execution);
            }

            void OnDispatching(HandlerExecutionTask dispatchable)
            {
               this.Log().Debug($"Dispatching {dispatchable.TransportTessage.TessageTypeEnum} tessage {dispatchable.TessageId} (executing: {ExecutingCount + 1}, waiting: {_readyQueue.Count})");
               _executing.Add(dispatchable, ExecutionState.Handling);
               GetCapacity(dispatchable).OnHandlingAttemptStarted();
               _readyQueue.StartExecution(dispatchable);
            }

            void CompleteExecution(HandlerExecutionTask execution, Exception? exception)
            {
               this.Log().Debug($"Done with {execution.TransportTessage.TessageTypeEnum} tessage {execution.TessageId}{(exception != null ? " (FAILED)" : "")} (executing: {ExecutingCount - 1}, waiting: {_readyQueue.Count})");
               StopExecuting(execution);
               _tessagesInFlightTracker.HandlingEnded(execution.TransportTessage, _endpointId, exception);
            }

            void StopExecuting(HandlerExecutionTask executing)
            {
               RemoveFromExecuting(executing);
               _readyQueue.EndExecution(executing);
            }

            void RemoveFromExecuting(HandlerExecutionTask executing)
            {
               State.Assert(_executing.Remove(executing, out var executionState), $"Tessage {executing.TessageId} ended an execution, but it was not being executed.");
               if(executionState == ExecutionState.Handling) GetCapacity(executing).OnHandlingAttemptEnded();
               else if(executionState == ExecutionState.RetryDue) GetCapacity(executing).RemovePendingRetry();
            }

            enum ExecutionState
            {
               Handling,

               WaitingForRetry,

               RetryDue
            }
         }
      }
   }
}
