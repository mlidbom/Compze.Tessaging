using System.Diagnostics.CodeAnalysis;
using System.Transactions;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Threading.Tasks;
using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging._private.CommitOrder;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging.TessageTypes;
using Compze.Threading;
using Compze.Threading.ResourceAccess;

namespace Compze.Tessaging.Engine._private;

sealed partial class TeventObservationDispatcher
{
   sealed class ObserverDispatchQueue
   {
      static readonly AsyncLocal<ObserverDispatchQueue?> CurrentObserverQueue = new();

      readonly TeventObserverRegistration _observer;
      readonly IScopeFactory _scopeFactory;
      readonly IBackgroundExceptionReporter _backgroundExceptionReporter;
      readonly ITessagesInFlightTracker _tessagesInFlightTracker;
      readonly ITaskRunner _taskRunner;
      readonly IAwaitableThreadShared<DispatchQueueState> _state = IAwaitableThreadShared.New(new DispatchQueueState());

      internal ObserverDispatchQueue(TeventObserverRegistration observer, IScopeFactory scopeFactory, IBackgroundExceptionReporter backgroundExceptionReporter, ITessagesInFlightTracker tessagesInFlightTracker, ITaskRunner taskRunner)
      {
         _observer = observer;
         _scopeFactory = scopeFactory;
         _backgroundExceptionReporter = backgroundExceptionReporter;
         _tessagesInFlightTracker = tessagesInFlightTracker;
         _taskRunner = taskRunner;
      }

      internal bool HasMatchingSubscription(Type wrapperTeventType) => _observer.IsMatchingWrapperType(wrapperTeventType);

      internal bool IsBusy => _state.Read(it => !it.IsDrained);

      internal bool IsCurrentObserverQueue => CurrentObserverQueue.Value == this;

      internal string ObserverDescription => $"the observer of {_observer.SubscribedTeventType.FullName}";

      internal void EnqueueCommittedObservations(IReadOnlyList<IPublisherTevent<ITevent>> committedTevents)
      {
         if(FindObservations(committedTevents) is not {} observations) return;
         //Report enqueueing before the current work completes so the tracker never briefly reports no tessages in flight.
         foreach(var observation in observations) ReportQueued(observation);
         var outcome = _state.Update(it =>
         {
            if(it.HasEnded) return EnqueueOutcome.DroppedAfterObserverEnd;
            it.PendingObservations.Enqueue(observations);
            return it.TryStartPump() ? EnqueueOutcome.QueuedWithPumpStartRequired : EnqueueOutcome.Queued;
         });

         switch(outcome)
         {
            case EnqueueOutcome.QueuedWithPumpStartRequired: StartPumpWithoutExecutionContext(); break;
            case EnqueueOutcome.DroppedAfterObserverEnd:
               foreach(var observation in observations) ReportDispatched(observation);
               break;
         }
      }

      internal UnitOfWorkPosition? EnqueuePendingObservations(IReadOnlyList<IPublisherTevent<ITevent>> tevents)
      {
         if(FindObservations(tevents) is not {} observations) return null;
         foreach(var observation in observations) ReportQueued(observation);
         var position = _state.Update(it => it.HasEnded ? null : it.PendingObservations.EnqueuePending(observations));
         if(position == null)
         {
            foreach(var observation in observations) ReportDispatched(observation);
            return null;
         }
         return new UnitOfWorkPosition(this, position);
      }

      internal sealed class UnitOfWorkPosition
      {
         readonly ObserverDispatchQueue _queue;
         readonly CommitOrderedQueue<IReadOnlyList<IPublisherTevent<ITevent>>>.Position _position;

         internal UnitOfWorkPosition(ObserverDispatchQueue queue, CommitOrderedQueue<IReadOnlyList<IPublisherTevent<ITevent>>>.Position position)
         {
            _queue = queue;
            _position = position;
         }

         internal void Commit() => _queue.Commit(_position);

         internal void Withdraw() => _queue.Withdraw(_position);
      }

      void Commit(CommitOrderedQueue<IReadOnlyList<IPublisherTevent<ITevent>>>.Position position)
      {
         //Commit returns false if the queue has ended: ending it removed the position, and reported its observations as dispatched.
         if(_state.Update(it => it.PendingObservations.Commit(position) && it.TryStartPump())) StartPumpWithoutExecutionContext();
      }

      void Withdraw(CommitOrderedQueue<IReadOnlyList<IPublisherTevent<ITevent>>>.Position position)
      {
         var (withdrawn, startPump) = _state.Update(it => (it.PendingObservations.Withdraw(position), it.TryStartPump()));
         foreach(var observation in withdrawn) ReportDispatched(observation);
         if(startPump) StartPumpWithoutExecutionContext();
      }

      IReadOnlyList<IReadOnlyList<IPublisherTevent<ITevent>>>? FindObservations(IReadOnlyList<IPublisherTevent<ITevent>> tevents) =>
         _observer.GetObservations(tevents).ToList() is { Count: > 0 } observations ? observations : null;

      internal int End()
      {
         var dropped = _state.Update(IReadOnlyList<IReadOnlyList<IPublisherTevent<ITevent>>> (it) =>
         {
            if(it.HasEnded) return [];
            it.HasEnded = true;
            return it.DropUnstartedObservations();
         });
         foreach(var observation in dropped) ReportDispatched(observation);
         return dropped.Count;
      }

      internal void OnFinalCallCompleted(Action callback)
      {
         var isFinalCallCompleted = _state.Update(it =>
         {
            State.Assert(it.HasEnded, () => $"The last call of a queue is known only after the queue has ended. Call {nameof(End)} first.");
            if(!it.Pumping) return true;
            it.FinalCallCallbacks.Add(callback);
            return false;
         });
         if(isFinalCallCompleted) callback();
      }

      ///<returns>Whether the queue was busy when this was called. A timeout throws.</returns>
      internal async Task<bool> AwaitDrainedAsync(WaitTimeout timeout, CancellationToken cancellationToken)
      {
         var wasBusy = IsBusy;
         if(wasBusy) await _state.AwaitAsync(it => it.IsDrained, cancellationToken, timeout).caf();
         return wasBusy;
      }

      void StartPumpWithoutExecutionContext() => _ = ExecutionContext.RunWithFlowSuppressedAsync(() => _taskRunner.RunAsync(PumpTaskName, PumpUntilEmptyAsync));

      const string PumpTaskName = "Tevent observation dispatch";

      async Task PumpUntilEmptyAsync()
      {
         try
         {
            await DispatchUntilEmptyAsync().caf();
         }
         catch(Exception failure)
         {
            var observationsDropped = EndOnPumpFailure();
            throw new InvalidOperationException($"The dispatch queue for the observer of {_observer.SubscribedTeventType.FullName} failed outside the observer's call. The queue has ended, and the {observationsDropped} observations that were still queued have been dropped.", failure);
         }
      }

      int EndOnPumpFailure()
      {
         var (dropped, completionCallbacks) = _state.Update((IReadOnlyList<IReadOnlyList<IPublisherTevent<ITevent>>> Dropped, IReadOnlyList<Action> CompletionCallbacks) (it) =>
         {
            it.HasEnded = true;
            it.Pumping = false;
            return (it.DropUnstartedObservations(), it.DrainFinalCallCallbacks());
         });
         foreach(var observation in dropped) ReportDispatched(observation);
         foreach(var callback in completionCallbacks) callback();
         return dropped.Count;
      }

      async Task DispatchUntilEmptyAsync()
      {
         State.Assert(Transaction.Current == null,
                      () => $"The dispatch of tevent observations has an ambient transaction, although it was started with {nameof(ExecutionContext)} flow suppressed. An observer must never enlist in a caller's transaction.");
         while(true)
         {
            var (nextObservation, completionCallbacks) = _state.Update((IReadOnlyList<IPublisherTevent<ITevent>>? Next, IReadOnlyList<Action> CompletionCallbacks) (it) =>
            {
               if(it.TryTakeNextObservation(out var next)) return (next, []);
               it.Pumping = false;
               return (null, it.DrainFinalCallCallbacks());
            });
            if(nextObservation == null)
            {
               foreach(var callback in completionCallbacks) callback();
               return;
            }

            if(await TryDispatchToObserverAsync(nextObservation).caf()) ReportDispatched(nextObservation);
         }
      }

      async Task<bool> TryDispatchToObserverAsync(IReadOnlyList<IPublisherTevent<ITevent>> observation)
      {
         //The value is set inside this async method. So it flows into the observer's call, and the pump no longer has it once
         //this method has returned.
         CurrentObserverQueue.Value = this;
         //Each call gets a new scope. What the observer resolves must not belong to any caller's scope. No execution context
         //flows from the publisher to the pump, so there is no ambient transaction to join.
         if(TryBeginScope() is not {} scope) return false;
         try
         {
            await using var _ = scope.caf();
            if(!_state.Update(it => it.TryStartCall())) return false;
            await _observer.ObserveAsync(observation, scope.Resolver).caf();
         }
#pragma warning disable CA1031 //An exception from an observer is reported and the call is never retried. It must not prevent the queue from dispatching the remaining observations.
         catch(Exception exception)
#pragma warning restore CA1031
         {
            _backgroundExceptionReporter.ReportException(exception);
         }
         return true;
      }

      IScope? TryBeginScope()
      {
         try
         {
            return _scopeFactory.BeginScope();
         }
         catch(ObjectDisposedException)
         {
            _state.Update(it => { it.AreScopesRejected = true; });
            return null;
         }
      }

      void ReportQueued(IReadOnlyList<IPublisherTevent<ITevent>> observation)
      {
         foreach(var tevent in observation) _tessagesInFlightTracker.TeventObservationQueued(tevent.GetType());
      }

      void ReportDispatched(IReadOnlyList<IPublisherTevent<ITevent>> observation)
      {
         foreach(var tevent in observation) _tessagesInFlightTracker.TeventObservationDispatched(tevent.GetType());
      }

      enum EnqueueOutcome
      {
         Queued,
         QueuedWithPumpStartRequired,
         DroppedAfterObserverEnd
      }

      class DispatchQueueState
      {
         internal readonly CommitOrderedQueue<IReadOnlyList<IPublisherTevent<ITevent>>> PendingObservations = new();
         internal bool Pumping;

         IReadOnlyList<IPublisherTevent<ITevent>>? _takenObservation;

         internal bool AreScopesRejected;

         internal bool IsDrained => !Pumping && _takenObservation == null && PendingObservations.Count == 0;

         internal bool TryStartPump()
         {
            if(Pumping || AreScopesRejected || !PendingObservations.CanDequeue) return false;
            Pumping = true;
            return true;
         }

         internal bool TryTakeNextObservation([MaybeNullWhen(false)] out IReadOnlyList<IPublisherTevent<ITevent>> observation)
         {
            observation = null;
            if(AreScopesRejected || !PendingObservations.TryDequeue(out observation)) return false;
            _takenObservation = observation;
            return true;
         }

         internal bool TryStartCall()
         {
            if(_takenObservation == null) return false;
            _takenObservation = null;
            return true;
         }

         internal IReadOnlyList<IReadOnlyList<IPublisherTevent<ITevent>>> DropUnstartedObservations()
         {
            IReadOnlyList<IReadOnlyList<IPublisherTevent<ITevent>>> dropped = [..(_takenObservation == null ? [] : new[] { _takenObservation }), ..PendingObservations.Clear()];
            _takenObservation = null;
            return dropped;
         }
         internal bool HasEnded;
         internal readonly List<Action> FinalCallCallbacks = [];

         internal IReadOnlyList<Action> DrainFinalCallCallbacks()
         {
            IReadOnlyList<Action> callbacks = [..FinalCallCallbacks];
            FinalCallCallbacks.Clear();
            return callbacks;
         }
      }
   }
}
