using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Threading;
using Compze.TypeIdentifiers;
using Compze.Tessaging._private.SystemBX.ThreadingBX;

namespace Compze.Tessaging.TessageBus._private.BestEffortDelivery;

sealed class BestEffortAttachments(EndpointInstance instance, SubscriptionNotificationHandlers handlers, ITypeMap typeMap, SubscriptionNotificationRetry retry)
{
   readonly EndpointInstance _instance = instance;
   readonly SubscriptionNotificationHandlers _handlers = handlers;
   readonly ITypeMap _typeMap = typeMap;
   readonly SubscriptionNotificationRetry _retry = retry;
   readonly IMonitor _monitor = IMonitor.New();
   readonly Dictionary<EndpointId, BestEffortAttachment> _attached = [];
   long _number;
   internal long Number => Volatile.Read(ref _number);

   internal BestEffortAttachment Attach(EndpointConnection connection, IEndpointInformationQueryTransport transport, ITaskRunner tasks, CancellationToken stopping) =>
      _monitor.Locked(() =>
      {
         var peer = connection.EndpointInformation;
         var isInterested = peer.SubscriptionNotifications.PublishersOfInterest.Contains(_instance.Endpoint);
         var number = isInterested ? _number + 1 : 0;
         var attachment = new BestEffortAttachment(_instance, _handlers, connection, _typeMap, transport, number, _retry, stopping);
         _attached.Add(peer.Id, attachment);
         if(isInterested) Volatile.Write(ref _number, number);
         attachment.Start(tasks);
         return attachment;
      });

   internal void Detach(EndpointId peer) => _monitor.Locked(() => _attached.Remove(peer));

   internal void CheckNewSubscribersOnCommit(long publicationAttachmentNumber, Type wrapperType)
   {
      if(publicationAttachmentNumber == Number) return;
      _monitor.Locked(() =>
      {
         foreach(var attachment in _attached.Values)
            if(attachment.IsMatchingSubscriberNewerThan(publicationAttachmentNumber, wrapperType)) attachment.NotifyDeliveryStartedOrResumed();
      });
   }

   internal SubscriptionAcknowledgement Confirm(SubscriberConfirmationRequest request) => _monitor.Locked(() =>
      new SubscriptionAcknowledgement(request.PublisherInstance == _instance.Id && _attached.TryGetValue(request.Subscriber, out var attachment)
                               && attachment.ConfirmSubscriber(request.SubscriberInstance)));
}
