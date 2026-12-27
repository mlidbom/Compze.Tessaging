using System.Transactions;
using Compze.Internals.TransactionsBX;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging.Peers._internal;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;
using Compze.Tessaging._private.Transport;
using Compze.Threading.ResourceAccess;

namespace Compze.Tessaging.TessageBus._private.BestEffortDelivery;

static class BestEffortTeventDeliveryRegistrar
{
   public static IComponentRegistrar BestEffortTeventDelivery(this IComponentRegistrar registrar, IReadOnlyList<EndpointId> requiredPeers, IReadOnlyList<EndpointId> unqueuedPeers, BestEffortSubscriptionDeclarations subscriptions)
      => registrar.Register(Singleton.For<SubscriptionNotificationRetry>().CreatedBy((TimeProvider clock) => new SubscriptionNotificationRetry(clock)))
                  .Register(Singleton.For<SubscriptionNotificationHandlers>()
                                     .CreatedBy((IScopeFactory scopes, EndpointInstance instance, SubscriptionNotificationRetry retry)
                                                   => subscriptions.Build(scopes, instance, retry)))
                  .Register(Singleton.For<BestEffortAttachments>()
                                     .CreatedBy((EndpointInstance instance, SubscriptionNotificationHandlers handlers, ITypeMap map, SubscriptionNotificationRetry retry)
                                                   => new BestEffortAttachments(instance, handlers, map, retry)))
                  .Register(Singleton.For<BestEffortTeventQueues>()
                                     .CreatedBy((ITypeMap typeMap, ITessagesInFlightTracker tessagesInFlightTracker) => new BestEffortTeventQueues(requiredPeers, unqueuedPeers, typeMap, tessagesInFlightTracker)))
                  //This factory creates the best-effort delivery stream of each of the router's connections. The stream drains
                  //the queue of the connection's peer. The outbox registers the factory of the exactly-once streams in the same
                  //way.
                  .Register(Singleton.For<TessagingConnection.BestEffortDeliveryStream.Factory>()
                                     .CreatedBy((BestEffortTeventQueues queues, BestEffortAttachments attachments) => new TessagingConnection.BestEffortDeliveryStream.Factory(queues, attachments)))
                  .Register(BestEffortTeventDeliveryLeg.RegisterWith);
}

partial class BestEffortTeventDeliveryLeg : IBestEffortTeventDeliveryLeg
{
   internal static void RegisterWith(IComponentRegistrar registrar)
      //Because of this registration, the endpoint's IUnitOfWorkTeventPublisher delivers best-effort tevents to other endpoints.
      => registrar.Register(Singleton.ForSet<IBestEffortTeventDeliveryLeg>()
                                     .CreatedBy((IPeerRegistry peerRegistry, BestEffortTeventQueues queues, ITessagesInFlightTracker tessagesInFlightTracker, ITypeMap typeMap, TessagingSerializer serializer, BestEffortAttachments attachments)
                                                   => new BestEffortTeventDeliveryLeg(peerRegistry, queues, tessagesInFlightTracker, typeMap, serializer, attachments)));

   readonly BestEffortAttachments _attachments;
   readonly IPeerRegistry _peerRegistry;
   readonly BestEffortTeventQueues _queues;
   readonly ITessagesInFlightTracker _tessagesInFlightTracker;
   readonly ITypeMap _typeMap;
   readonly TessagingSerializer _serializer;

   readonly IThreadShared<Dictionary<string, UnitOfWorkBatch>> _batchesByTransactionId = IThreadShared.New(new Dictionary<string, UnitOfWorkBatch>());

   BestEffortTeventDeliveryLeg(IPeerRegistry peerRegistry, BestEffortTeventQueues queues, ITessagesInFlightTracker tessagesInFlightTracker, ITypeMap typeMap, TessagingSerializer serializer, BestEffortAttachments attachments)
   {
      _attachments = attachments;
      _peerRegistry = peerRegistry;
      _queues = queues;
      _tessagesInFlightTracker = tessagesInFlightTracker;
      _typeMap = typeMap;
      _serializer = serializer;
   }

   public void PublishBestEffort(IPublisherTevent<IRemotableTevent> wrappedTevent)
   {
      //The known subscribers include peers that are not connected. The local handlers are not among them, because they run in
      //this process. Until a required peer is discovered, it gets every publication, because its subscriptions are unknown. The
      //queues are read before the registry, because discovery records the advertisement before it filters the held tevents. In
      //the opposite order, a peer that is being discovered could be missed in both.
      var attachmentNumber = _attachments.Number;
      var wrapperType = wrappedTevent.GetType();
      var peersAwaitingDiscovery = _queues.PeersAwaitingDiscovery;
      var subscriberIds = peersAwaitingDiscovery.Count == 0
                             ? _peerRegistry.GetSubscriberIds(wrappedTevent)
                             : [..peersAwaitingDiscovery.Union(_peerRegistry.GetSubscriberIds(wrappedTevent))];
      var transaction = Transaction.Current._assert().NotNull();
      var reservations = new List<BestEffortTeventQueues.PeerQueue>(subscriberIds.Count);
      try
      {
         foreach(var subscriberId in subscriberIds)
         {
            var queue = _queues.GetOrCreateQueue(subscriberId);
            if(queue.TryReserveSlot()) reservations.Add(queue);
         }
         if(reservations.Count == 0)
         {
            RegisterSubscriberCheckForUnreservedPublication(transaction, attachmentNumber, wrapperType);
            return;
         }

         var envelope = SerializeForDelivery(wrappedTevent);
         this.Log().Debug($"Publishing best-effort tevent {envelope.TessageId} ({wrappedTevent.GetType().Name}) to {reservations.Count} subscriber peer(s)");
         AddToUnitOfWorkBatch(transaction, new Publication(envelope, reservations, attachmentNumber, wrapperType));
      }
      catch
      {
         ReleaseReservations();
         throw;
      }

      void ReleaseReservations() => reservations.ForEach(it => it.ReleaseReservation());
   }

   //Without reservations, the commit callback needs only the attachment number and the wrapper type, so the tevent itself can be
   //garbage collected.
   void RegisterSubscriberCheckForUnreservedPublication(Transaction transaction, long attachmentNumber, Type wrapperType) =>
      transaction.OnCommittedSuccessfully(() => _attachments.CheckNewSubscribersOnCommit(attachmentNumber, wrapperType));

   TransportTessage.Outgoing SerializeForDelivery(IPublisherTevent<IRemotableTevent> wrappedTevent) =>
      TransportTessage.Outgoing.Create(wrappedTevent, TessageId.New(), _typeMap, _serializer);

   void AddToUnitOfWorkBatch(Transaction transaction, Publication publication)
   {
      var newBatch = _batchesByTransactionId.Locked(UnitOfWorkBatch? (batches) =>
      {
         var transactionId = transaction.TransactionInformation.LocalIdentifier;
         if(batches.TryGetValue(transactionId, out var batch))
         {
            batch.Add(publication);
            return null;
         }

         batches.Add(transactionId, batch = new UnitOfWorkBatch(this, transactionId, publication));
         return batch;
      });

      newBatch?.EnlistInUnitOfWork();
   }
}
