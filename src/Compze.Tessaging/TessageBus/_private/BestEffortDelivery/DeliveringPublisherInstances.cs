using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging._internal.Transport;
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
      Instance? _delivering;
      Instance? _previous;
      bool _isHandlingTevent;

      internal void OnInstanceActivity(EndpointInstance instance, IClientInstancePresence sender)
      {
         if(_delivering == null) _delivering = new Instance(instance, sender, requestStartHandlersOnHandover: false);
         else if(_delivering.Is(instance)) _delivering.Sender = sender;
         else if(_previous?.Is(instance) == true) UpdatePreviousInstanceConnection(sender);
         else if(instance.IsNewerThan(_delivering.Identity)) HandOverTo(new Instance(instance, sender, requestStartHandlersOnHandover: false));
         else if(IsDeliveringInstanceDisconnectedAndIdle)
         {
            _owner.Log().Info($"{_delivering.Identity} delivers no more: its connection has ended. Best-effort tevents of the earlier {instance} are handled again, from now on.");
            HandOverTo(new Instance(instance, sender, requestStartHandlersOnHandover: true));
         }
      }

      internal bool CanDecideTeventHandling(EndpointInstance instance)
      {
         if(_delivering?.Is(instance) == true) return _previous == null && !_isHandlingTevent;
         if(_previous?.Is(instance) == true) return _previous.HasAcceptedFinalTevent || !_isHandlingTevent;
         return true;
      }

      internal bool TryStartHandlingTevent(EndpointInstance instance)
      {
         if(_delivering?.Is(instance) == true)
         {
            _isHandlingTevent = true;
            return true;
         }
         if(_previous?.Is(instance) != true || _previous.HasAcceptedFinalTevent)
         {
            _owner.Log().Info($"Dropped a best-effort tevent of {instance}: it delivers no more, since {_delivering!.Identity} is delivering.");
            return false;
         }
         _previous.HasAcceptedFinalTevent = true;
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
         if(_delivering?.Is(instance) != true) return;
         if(_previous == null) accept();
         else _delivering.DeferNoticeAcceptance(accept);
      }

      internal void Stop() => _previous?.StopHandoverTimer();

      bool IsDeliveringInstanceDisconnectedAndIdle => _delivering!.Sender.Ended.IsCompleted && !(_previous == null && _isHandlingTevent);

      void HandOverTo(Instance next)
      {
         if(_previous == null)
         {
            var previous = _previous = _delivering!;
            previous.HasAcceptedFinalTevent = _isHandlingTevent;
            previous.StartHandoverTimer(_owner._clock, () => _owner._monitor.Update(() =>
            {
               if(_previous != previous || _owner._stopping.IsCancellationRequested) return;
               previous.HasHandoverTimedOut = true;
               CompleteHandoverIfReady();
            }));
            MonitorPreviousInstanceDisconnect();
         }
         _delivering = next;
         CompleteHandoverIfReady();
      }

      void UpdatePreviousInstanceConnection(IClientInstancePresence sender)
      {
         _previous!.Sender = sender;
         MonitorPreviousInstanceDisconnect();
      }

      void MonitorPreviousInstanceDisconnect() =>
         _ = _previous!.Sender.Ended.ContinueWith(_ => _owner._monitor.Update(CompleteHandoverIfReady), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);

      void CompleteHandoverIfReady()
      {
         if(_previous == null || _isHandlingTevent) return;
         if(!(_previous.HasAcceptedFinalTevent || _previous.Sender.Ended.IsCompleted || _previous.HasHandoverTimedOut)) return;
         if(_previous.HasHandoverTimedOut && !_previous.HasAcceptedFinalTevent && !_previous.Sender.Ended.IsCompleted)
            _owner.Log().Warning($"Best-effort delivery passed from {_previous.Identity} to {_delivering!.Identity} after waiting {HandoverTimeout} for the earlier instance's last tevent, which may be lost: it stayed connected and delivered nothing.");
         _previous.StopHandoverTimer();
         _previous = null;
         _delivering!.StartDelivery(_owner._handlers, _endpoint);
      }
   }

   sealed class Instance(EndpointInstance identity, IClientInstancePresence sender, bool requestStartHandlersOnHandover)
   {
      readonly List<Action> _pendingNoticeAcceptances = [];
      readonly bool _requestStartHandlersOnHandover = requestStartHandlersOnHandover;
      ITimer? _handoverTimer;

      internal EndpointInstance Identity { get; } = identity;

      internal IClientInstancePresence Sender { get; set; } = sender;

      internal bool HasAcceptedFinalTevent { get; set; }

      internal bool HasHandoverTimedOut { get; set; }

      internal bool Is(EndpointInstance instance) => Identity == instance;

      internal void DeferNoticeAcceptance(Action accept) => _pendingNoticeAcceptances.Add(accept);

      internal void StartHandoverTimer(TimeProvider clock, Action onTimeout) =>
         _handoverTimer = clock.CreateTimer(_ => onTimeout(), null, HandoverTimeout, Timeout.InfiniteTimeSpan);
      internal void StopHandoverTimer() => _handoverTimer?.Dispose();

      internal void StartDelivery(SubscriptionNotificationHandlers handlers, EndpointId publisher)
      {
         if(_requestStartHandlersOnHandover) handlers.RequestHandlersFor(publisher);
         _pendingNoticeAcceptances.ForEach(accept => accept());
         _pendingNoticeAcceptances.Clear();
      }
   }
}
