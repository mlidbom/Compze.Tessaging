using Compze.Internals.Contracts;
using Compze.TypeIdentifiers;
using Compze.DependencyInjection;
using Compze.Threading.Tasks;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging.TessageBus._private.TessageHandling.Dispatching;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging.TessageBus._private.BestEffortDelivery;

namespace Compze.Tessaging.TessageBus._private;

static class BestEffortTessagingRequestHandlersRegistrar
{
   public static IComponentRegistrar BestEffortTessagingRequestHandlers(this IComponentRegistrar registrar)
      => registrar.Register(BestEffortTeventDirectDispatcher.RegisterWith)
                  .Register(DeliveringPublisherInstances.RegisterWith)
                  .Register(_private.BestEffortTessagingRequestHandlers.RegisterWith);
}

class BestEffortTessagingRequestHandlers : ITransportRequestHandlerContribution
{
   public static void RegisterWith(IComponentRegistrar registrar) =>
      registrar.Register(
         Singleton.ForSet<ITransportRequestHandlerContribution>()
                  .CreatedBy((BestEffortTeventDirectDispatcher dispatcher, DeliveringPublisherInstances deliveringPublisherInstances,
                              TessagingSerializer serializer, ITypeMap typeMap, ReceivedTessageTypes receivedTessageTypes,
                              ITessagesInFlightTracker tracker, EndpointConfiguration configuration)
                                => new BestEffortTessagingRequestHandlers(dispatcher, deliveringPublisherInstances, serializer, typeMap,
                                                                          receivedTessageTypes, tracker, configuration.Id)));

   public IReadOnlyDictionary<TransportRequestKind, TransportRequestHandler> RequestHandlers { get; }

   BestEffortTessagingRequestHandlers(BestEffortTeventDirectDispatcher dispatcher, DeliveringPublisherInstances deliveringPublisherInstances,
                                     TessagingSerializer serializer, ITypeMap typeMap, ReceivedTessageTypes receivedTessageTypes,
                                     ITessagesInFlightTracker tracker, EndpointId endpointId)
   {
      RequestHandlers = new Dictionary<TransportRequestKind, TransportRequestHandler>
      {
         [TransportRequestKind.BestEffortTevent] = DispatchDirectlyAsync
      };

      return;

      //The acknowledgement is sent after the handlers have run. A sender has only one tessage in flight to each receiver, so the
      //tessages are also handled in the order in which they were sent. A dropped tevent is acknowledged too, because the
      //publisher can't do anything about it.
      async Task<string> DispatchDirectlyAsync(TransportRequest request, RemoteCallLifetime? _, CancellationToken endpointForcedStop)
      {
         receivedTessageTypes.AssertTessageTypeMapped(request);
         var tevent = new TransportTessage.Incoming(request.Body, request.PayloadTypeIdString, request.TessageId, typeMap, serializer);
         var publisher = request.Publisher._assert().NotNull();
         var sender = request.SenderPresence._assert().NotNull();
         tracker.EnqueuedForHandling(tevent, endpointId, handlingStep: null);
         try
         {
            await deliveringPublisherInstances.HandleInPublisherOrderAsync(publisher, sender, () => dispatcher.DispatchAsync(tevent, endpointForcedStop)).caf();
         }
         finally
         {
            tracker.HandlingEnded(tevent, endpointId, exception: null);
         }
         return "";
      }
   }
}
