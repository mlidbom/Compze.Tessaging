using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Threading;
using Compze.Tessaging.TessageBus._private.Inbox;

namespace Compze.Tessaging.Administration._private.Tevents;

sealed partial class AdministrationTeventDispatcher
{
   readonly InboxClock _clock;

   readonly EndpointId _endpointId;
   readonly IReadOnlyList<ObserverQueue> _observerQueues;
   readonly DroppingDispatchQueue<Func<IAdministrationTevent>> _published;
   volatile bool _hasStopped;

   internal static void RegisterWith(IComponentRegistrar registrar, IReadOnlyList<AdministrationTeventObserver> observers) =>
      registrar.Register(Singleton.For<AdministrationTeventDispatcher>()
                                  .CreatedBy((EndpointId endpointId, IScopeFactory scopeFactory, IBackgroundExceptionReporter backgroundExceptionReporter, ITaskRunner taskRunner, AdministrationSettings settings, InboxClock clock)
                                                => new AdministrationTeventDispatcher(endpointId, observers, scopeFactory, backgroundExceptionReporter, taskRunner, settings, clock)));

   AdministrationTeventDispatcher(EndpointId endpointId, IReadOnlyList<AdministrationTeventObserver> observers, IScopeFactory scopeFactory, IBackgroundExceptionReporter backgroundExceptionReporter, ITaskRunner taskRunner, AdministrationSettings settings, InboxClock clock)
   {
      _endpointId = endpointId;
      _clock = clock;
      _observerQueues = [..observers.Select(observer => new ObserverQueue(observer, endpointId, scopeFactory, backgroundExceptionReporter, taskRunner, settings.TeventQueueCapacity))];
      _published = new DroppingDispatchQueue<Func<IAdministrationTevent>>("Administration tevent publishing", settings.TeventQueueCapacity, DispatchToObserversAsync,
                                                                          onItemsDropped: earliestDroppedUtc =>
                                                                          {
                                                                             NotifyTeventsDropped(earliestDroppedUtc);
                                                                             return Task.CompletedTask;
                                                                          },
                                                                          backgroundExceptionReporter, taskRunner);
   }

   internal void PublishTessageHandlingAttemptFailed(FailingTessage tessage, Exception failure) =>
      Publish(_clock.UtcNowToStore, () => TessageHandlingAttemptFailed.Create(_endpointId, tessage, failure));

   internal void PublishTessageMarkedFailed(FailingTessage tessage, DateTime markedFailedUtc, Exception lastFailure) =>
      Publish(markedFailedUtc, () => TessageMarkedFailed.Create(_endpointId, tessage, markedFailedUtc, lastFailure));

   internal void PublishTessageMarkedFailed(FailingTessage tessage, DateTime markedFailedUtc, HandlingFailure lastFailure) =>
      Publish(markedFailedUtc, () => TessageMarkedFailed.Create(_endpointId, tessage, markedFailedUtc, lastFailure));

   internal bool HasObservers => _observerQueues.Count > 0;

   internal async Task RepublishTessageMarkedFailedAsync(FailingTessage tessage, DateTime markedFailedUtc, HandlingFailure lastFailure, CancellationToken cancellationToken)
   {
      if(!HasObservers || _hasStopped) return;
      await _published.EnqueueWhenCapacityAvailableAsync(() => TessageMarkedFailed.Create(_endpointId, tessage, markedFailedUtc, lastFailure), markedFailedUtc, cancellationToken).caf();
   }

   void Publish(DateTime occurredUtc, Func<IAdministrationTevent> createTevent)
   {
      if(!HasObservers || _hasStopped) return;
      _published.TryEnqueue(createTevent, occurredUtc);
   }

   Task DispatchToObserversAsync(Func<IAdministrationTevent> createTevent, DateTime occurredUtc)
   {
      var tevent = createTevent();
      var hasDroppedTevents = false;
      foreach(var observerQueue in _observerQueues.Where(it => it.CanObserve(tevent)))
         hasDroppedTevents |= !observerQueue.TryEnqueue(tevent, occurredUtc);

      if(hasDroppedTevents) NotifyTeventsDropped(occurredUtc);
      return Task.CompletedTask;
   }

   //If this notification also overflows the queue, the queue notifies its observer when capacity becomes available.
   void NotifyTeventsDropped(DateTime earliestDroppedUtc)
   {
      var teventsDropped = new AdministrationTeventsDropped(_endpointId, earliestDroppedUtc);
      foreach(var observerQueue in _observerQueues.Where(it => it.CanObserve(teventsDropped)))
         observerQueue.TryEnqueue(teventsDropped, earliestDroppedUtc);
   }

   internal async Task StopAsync()
   {
      _hasStopped = true;
      //Observers publish no administration tevents, so once the published tevents have reached the observers' queues, nothing
      //more enters those queues.
      await _published.AwaitDrainedAsync(WaitTimeout.Infinite).caf();
      foreach(var observerQueue in _observerQueues) await observerQueue.AwaitDrainedAsync(WaitTimeout.Infinite).caf();
   }
}
