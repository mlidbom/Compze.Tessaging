using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging._private.Transport;
using Compze.Threading;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.TessageBus._private.BestEffortDelivery;

sealed class DeliveringPublisherInstances : IDisposable
{
   internal static readonly TimeSpan HandoverTimeout = TimeSpan.FromSeconds(10);

   internal static void RegisterWith(IComponentRegistrar registrar) =>
      registrar.Register(Singleton.For<DeliveringPublisherInstances>()
                                  .CreatedBy((SubscriptionNotificationHandlers handlers, TimeProvider clock) => new DeliveringPublisherInstances(handlers, clock)));

   readonly IAwaitableMonitor _monitor = IAwaitableMonitor.New();
   readonly Dictionary<EndpointId, Publisher> _publishers = [];
   readonly SubscriptionNotificationHandlers _handlers;
   readonly TimeProvider _clock;
   readonly CancellationTokenSource _stopping = new();

   DeliveringPublisherInstances(SubscriptionNotificationHandlers handlers, TimeProvider clock)
   {
      _handlers = handlers;
      _clock = clock;
   }

   internal async Task HandleInPublisherOrderAsync(EndpointInstance publisher, IClientInstancePresence sender, Func<Task> handle)
   {
      var publisherState = _monitor.Update(() =>
      {
         var it = GetOrCreatePublisher(publisher.Endpoint);
         it.OnInstanceActivity(publisher, sender);
         return it;
      });
      bool handling;
      try { handling = await _monitor.UpdateWhenAsync(() => publisherState.CanDecideTeventHandling(publisher), () => publisherState.TryStartHandlingTevent(publisher), _stopping.Token).caf(); }
      catch(OperationCanceledException) when(_stopping.IsCancellationRequested) { return; }
      if(!handling) return;
      try { await handle().caf(); }
      finally { _monitor.Update(publisherState.OnTeventHandled); }
   }

   internal SubscriptionAcknowledgement Accept(DeliveryStartedOrResumedNotice notice, IClientInstancePresence sender)
   {
      if(!_handlers.CanAccept(notice) || _stopping.IsCancellationRequested) return new SubscriptionAcknowledgement(false);
      var publisher = new EndpointInstance(notice.Publisher, notice.PublisherInstance);
      _monitor.Update(() => GetOrCreatePublisher(notice.Publisher).OnNoticeReceived(publisher, sender, () => _handlers.Accept(notice)));
      return new SubscriptionAcknowledgement(true);
   }

   internal void Stop()
   {
      _stopping.Cancel();
      _monitor.Update(() =>
      {
         foreach(var publisher in _publishers.Values) publisher.Stop();
      });
   }

   public void Dispose() => _stopping.Dispose();

   Publisher GetOrCreatePublisher(EndpointId endpoint)
   {
      if(!_publishers.TryGetValue(endpoint, out var publisher)) _publishers.Add(endpoint, publisher = new Publisher(endpoint, this));
      return publisher;
   }

   sealed class Publisher(EndpointId endpoint, DeliveringPublisherInstances owner)
   {
      readonly EndpointId _endpoint = endpoint;
      readonly DeliveringPublisherInstances _owner = owner;
      Instance? _deliveringInstance;
      Instance? _previousInstance;
      bool _isHandlingTevent;

      internal void OnInstanceActivity(EndpointInstance instance, IClientInstancePresence sender)
      {
         if(_deliveringInstance == null) _deliveringInstance = new Instance(instance, sender, invokeStartHandlersOnHandover: false);
         else if(_deliveringInstance.HasIdentity(instance)) _deliveringInstance.Sender = sender;
         else if(_previousInstance?.HasIdentity(instance) == true) UpdatePreviousInstanceConnection(sender);
         else if(instance.IsNewerThan(_deliveringInstance.Identity)) HandOverTo(new Instance(instance, sender, invokeStartHandlersOnHandover: false));
         else if(IsDeliveringInstanceDisconnectedAndIdle)
         {
            _owner.Log().Info($"{_deliveringInstance.Identity} delivers no more: its connection has ended. Best-effort tevents of the earlier {instance} are handled again, from now on.");
            HandOverTo(new Instance(instance, sender, invokeStartHandlersOnHandover: true));
         }
      }

      internal bool CanDecideTeventHandling(EndpointInstance instance)
      {
         if(_deliveringInstance?.HasIdentity(instance) == true) return _previousInstance == null && !_isHandlingTevent;
         if(_previousInstance?.HasIdentity(instance) == true) return _previousInstance.HasAcceptedFinalTevent || !_isHandlingTevent;
         return true;
      }

      internal bool TryStartHandlingTevent(EndpointInstance instance)
      {
         if(_deliveringInstance?.HasIdentity(instance) == true)
         {
            _isHandlingTevent = true;
            return true;
         }
         if(_previousInstance?.HasIdentity(instance) != true || _previousInstance.HasAcceptedFinalTevent)
         {
            _owner.Log().Info($"Dropped a best-effort tevent of {instance}: it delivers no more, since {_deliveringInstance!.Identity} is delivering.");
            return false;
         }
         _previousInstance.HasAcceptedFinalTevent = true;
         _isHandlingTevent = true;
         return true;
      }

      internal void OnTeventHandled()
      {
         _isHandlingTevent = false;
         CompleteHandoverIfReady();
      }

      internal void OnNoticeReceived(EndpointInstance instance, IClientInstancePresence sender, Action accept)
      {
         OnInstanceActivity(instance, sender);
         if(_deliveringInstance?.HasIdentity(instance) != true) return;
         if(_previousInstance == null) accept();
         else _deliveringInstance.DeferNoticeAcceptance(accept);
      }

      internal void Stop() => _previousInstance?.StopHandoverTimer();

      bool IsDeliveringInstanceDisconnectedAndIdle => _deliveringInstance!.Sender.Ended.IsCompleted && !(_previousInstance == null && _isHandlingTevent);

      void HandOverTo(Instance next)
      {
         if(_previousInstance == null)
         {
            var previous = _previousInstance = _deliveringInstance!;
            previous.HasAcceptedFinalTevent = _isHandlingTevent;
            previous.StartHandoverTimer(_owner._clock, () => _owner._monitor.Update(() =>
            {
               if(_previousInstance != previous || _owner._stopping.IsCancellationRequested) return;
               previous.HasHandoverTimedOut = true;
               CompleteHandoverIfReady();
            }));
            MonitorPreviousInstanceDisconnect();
         }
         _deliveringInstance = next;
         CompleteHandoverIfReady();
      }

      void UpdatePreviousInstanceConnection(IClientInstancePresence sender)
      {
         _previousInstance!.Sender = sender;
         MonitorPreviousInstanceDisconnect();
      }

      void MonitorPreviousInstanceDisconnect() =>
         _ = _previousInstance!.Sender.Ended.ContinueWith(_ => _owner._monitor.Update(CompleteHandoverIfReady), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);

      void CompleteHandoverIfReady()
      {
         if(_previousInstance == null || _isHandlingTevent) return;
         if(!(_previousInstance.HasAcceptedFinalTevent || _previousInstance.Sender.Ended.IsCompleted || _previousInstance.HasHandoverTimedOut)) return;
         if(_previousInstance.HasHandoverTimedOut && !_previousInstance.HasAcceptedFinalTevent && !_previousInstance.Sender.Ended.IsCompleted)
            _owner.Log().Warning($"Best-effort delivery passed from {_previousInstance.Identity} to {_deliveringInstance!.Identity} after waiting {HandoverTimeout} for the earlier instance's last tevent, which may be lost: it stayed connected and delivered nothing.");
         _previousInstance.StopHandoverTimer();
         _previousInstance = null;
         _deliveringInstance!.StartDelivery(_owner._handlers, _endpoint);
      }
   }

   sealed class Instance(EndpointInstance identity, IClientInstancePresence sender, bool invokeStartHandlersOnHandover)
   {
      readonly List<Action> _pendingNoticeAcceptances = [];
      readonly bool _invokeStartHandlersOnHandover = invokeStartHandlersOnHandover;
      ITimer? _handoverTimer;

      internal EndpointInstance Identity { get; } = identity;

      internal IClientInstancePresence Sender { get; set; } = sender;

      internal bool HasAcceptedFinalTevent { get; set; }

      internal bool HasHandoverTimedOut { get; set; }

      internal bool HasIdentity(EndpointInstance instance) => Identity == instance;

      internal void DeferNoticeAcceptance(Action accept) => _pendingNoticeAcceptances.Add(accept);

      internal void StartHandoverTimer(TimeProvider clock, Action onTimeout) =>
         _handoverTimer = clock.CreateTimer(_ => onTimeout(), null, HandoverTimeout, Timeout.InfiniteTimeSpan);
      internal void StopHandoverTimer() => _handoverTimer?.Dispose();

      internal void StartDelivery(SubscriptionNotificationHandlers handlers, EndpointId publisher)
      {
         if(_invokeStartHandlersOnHandover) handlers.RequestHandlersFor(publisher);
         _pendingNoticeAcceptances.ForEach(accept => accept());
         _pendingNoticeAcceptances.Clear();
      }
   }
}
