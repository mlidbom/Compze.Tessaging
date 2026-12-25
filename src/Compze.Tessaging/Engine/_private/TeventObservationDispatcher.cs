using Compze.Tessaging.TessageBus._private;
using Compze.Internals.Contracts;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Threading;
using Compze.Threading.ResourceAccess;
using Compze.Threading.Tasks;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Engine._private;

sealed partial class TeventObservationDispatcher : IDisposable
{
   internal static readonly WaitTimeout DefaultObserverQueueDrainTimeout = WaitTimeout.Seconds(30);

   readonly IReadOnlyList<ObserverDispatchQueue> _composedObserverQueues;
   readonly Action<TeventObserverRegistration> _assertDynamicObserverSubscriptionCovered;
   readonly IScopeFactory _scopeFactory;
   readonly IBackgroundExceptionReporter _backgroundExceptionReporter;
   readonly ITessagesInFlightTracker _tessagesInFlightTracker;
   readonly ITaskRunner _taskRunner;
   readonly IMonitor _dynamicObserversMonitor = IMonitor.New();
   volatile IReadOnlyList<ObserverDispatchQueue> _dynamicObserverQueues = [];
   readonly IAwaitableThreadShared<UncommittedUnitsOfWork> _uncommittedUnitsOfWork = IAwaitableThreadShared.New(new UncommittedUnitsOfWork());
   volatile bool _hasStopped;
   string? _stopTarget;
   volatile bool _wasDisposedBeforeStop;

   internal TeventObservationDispatcher(TessageHandlerMap handlerMap, IScopeFactory scopeFactory, IBackgroundExceptionReporter backgroundExceptionReporter, ITessagesInFlightTracker tessagesInFlightTracker, ITaskRunner taskRunner, Action<TeventObserverRegistration> assertDynamicObserverSubscriptionCovered)
   {
      _scopeFactory = scopeFactory;
      _backgroundExceptionReporter = backgroundExceptionReporter;
      _tessagesInFlightTracker = tessagesInFlightTracker;
      _taskRunner = taskRunner;
      _composedObserverQueues = [..handlerMap.TeventObserverRegistrations.Select(CreateObserverQueue)];
      _assertDynamicObserverSubscriptionCovered = assertDynamicObserverSubscriptionCovered;
   }

   public void EnqueueOnCommit(IUnitOfWorkResolver unitOfWork, IPublisherTevent<ITevent> wrappedTevent)
   {
      var newObservationBatch = _uncommittedUnitsOfWork.Update(UnitOfWorkBatch? (uncommittedUnitsOfWork) =>
      {
         if(uncommittedUnitsOfWork.FindBatch(unitOfWork.Id) is {} observations)
         {
            observations.Add(wrappedTevent);
            return null;
         }

         uncommittedUnitsOfWork.Add(observations = new UnitOfWorkBatch(this, unitOfWork.Id, wrappedTevent));
         return observations;
      });

      newObservationBatch?.EnlistInUnitOfWork();
   }

   public void QueueForObservers(IPublisherTevent<ITevent> wrappedTevent) => QueueCommittedTevents([wrappedTevent]);

   void QueueCommittedTevents(IReadOnlyList<IPublisherTevent<ITevent>> committedTevents)
   {
      AssertDispatchAllowed(committedTevents[0]);
      foreach(var queue in GetAllQueues()) queue.EnqueueCommittedObservations(committedTevents);
   }

   void AssertDispatchAllowed(IPublisherTevent<ITevent> committedTevent)
   {
      State.Assert(!_wasDisposedBeforeStop, $"{PrematureDisposalMessage}, so no observer will observe the {committedTevent.Tevent.GetType().FullName} committed afterwards. {StopBeforeDisposalGuidance}");
      Invariant.Assert(!_hasStopped, $"{_stopTarget} has stopped, yet {committedTevent.Tevent.GetType().FullName} was queued for its observers: nothing can be queued once the engine's stop has drained the observers, since its admission of units of work rejects every unit of work that would publish, and it waits for those it admitted before. Something committed or arrived past both.");
   }

   public bool HasMatchingObservers(Type wrapperTeventType) =>
      _composedObserverQueues.Any(it => it.HasMatchingSubscription(wrapperTeventType)) || _dynamicObserverQueues.Any(it => it.HasMatchingSubscription(wrapperTeventType));

   public IDynamicTeventObservation ObserveTevents(Action<ITeventObservationRegistrar> observe)
   {
      State.Assert(!_hasStopped, $"{_stopTarget} has stopped, so it publishes no more tevents: an observer created now would observe nothing. Create observers before stopping it.");
      List<TeventObserverRegistration> observers = [];
      HandlerRegistrar.RunCallback<TeventObservationRegistrar>(new(observers.Add), observe);
      observers.ForEach(_assertDynamicObserverSubscriptionCovered);

      IReadOnlyList<ObserverDispatchQueue> queues = [..observers.Select(CreateObserverQueue)];
      _uncommittedUnitsOfWork.Update(uncommittedUnitsOfWork =>
      {
         foreach(var unitOfWork in uncommittedUnitsOfWork.PendingCommits) unitOfWork.EnqueuePendingObservations(queues);
         _dynamicObserversMonitor.Locked(() => _dynamicObserverQueues = [.._dynamicObserverQueues, ..queues]);
      });
      return new DynamicObservation(this, queues);
   }

   void EndDynamicObservation(IReadOnlyList<ObserverDispatchQueue> queues)
   {
      foreach(var queue in queues)
      {
         queue.End();
         queue.OnFinalCallCompleted(() => _dynamicObserversMonitor.Locked(() => _dynamicObserverQueues = [.._dynamicObserverQueues.Where(it => it != queue)]));
      }
   }

   ObserverDispatchQueue CreateObserverQueue(TeventObserverRegistration observer) =>
      new(observer, _scopeFactory, _backgroundExceptionReporter, _tessagesInFlightTracker, _taskRunner);

   public async Task DrainAsync(WaitTimeout? queueDrainTimeout = null, CancellationToken cancellationToken = default)
   {
      bool anyQueueHadWork;
      do
      {
         anyQueueHadWork = false;
         foreach(var queue in GetAllQueues())
            anyQueueHadWork |= await queue.AwaitDrainedAsync(queueDrainTimeout ?? DefaultObserverQueueDrainTimeout, cancellationToken).caf();
      } while(anyQueueHadWork);
   }

   IEnumerable<ObserverDispatchQueue> GetAllQueues() => [.._composedObserverQueues, .._dynamicObserverQueues];

   internal string DescribeBusyObservers() =>
      GetAllQueues().Where(it => it.IsBusy).Select(it => it.ObserverDescription).ToList() is { Count: > 0 } busy
         ? $" The observers still observing: {string.Join("; ", busy)}."
         : "";

   public async Task StopAsync(string stopTarget, UnitOfWorkId? stopCallerUnitOfWork)
   {
      await _uncommittedUnitsOfWork.AwaitAsync(it => it.UnitsOfWork.All(unitOfWork => unitOfWork == stopCallerUnitOfWork)).caf();
      await DrainAsync(WaitTimeout.Infinite).caf();
      _stopTarget = stopTarget;
      _hasStopped = true;
   }

   public void Dispose()
   {
      if(_hasStopped) return;
      _wasDisposedBeforeStop = true;
      var observationsDropped = GetAllQueues().Sum(it => it.End());
      State.Assert(observationsDropped == 0, $"{PrematureDisposalMessage}, and {observationsDropped} tevent observations its observers had yet to make were dropped: the container rejects the scopes they run in once its disposal has begun. {StopBeforeDisposalGuidance}");
   }

   const string PrematureDisposalMessage = "The Tessaging engine's container was disposed before the engine had stopped";

   const string StopBeforeDisposalGuidance =
      $"Stop the engine first, with {nameof(ILocalTessagingEngine)}.{nameof(ILocalTessagingEngine.StopAsync)}, then dispose its container.";
}
