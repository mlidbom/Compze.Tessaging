using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._internal.Transport;

namespace Compze.Tessaging._private.Transport;

static class TransportMessagePosterRegistrar
{
   public static IComponentRegistrar TessagingTransportMessagePoster(this IComponentRegistrar registrar)
      => registrar.Register(TransportMessagePoster.RegisterWith);
}

class TransportMessagePoster : ITransportMessagePoster
{
   public static void RegisterWith(IComponentRegistrar registrar)
      => registrar.Register(Singleton.For<ITransportMessagePoster>()
                                     .CreatedBy((IEndpointTransportClient transportClient, EndpointInstance instance) => new TransportMessagePoster(transportClient, instance)));

   readonly IEndpointTransportClient _transportClient;
   readonly EndpointInstance _instance;

   TransportMessagePoster(IEndpointTransportClient transportClient, EndpointInstance instance)
   {
      _transportClient = transportClient;
      _instance = instance;
   }

   public async Task PostAsync(TransportTessage.Outgoing bestEffortTevent, EndpointAddress endPointAddress, CancellationToken cancellationToken)
   {
      Argument.Assert(bestEffortTevent.TessageTypeEnum == TransportTessageType.BestEffortTevent);
      await _transportClient.SendAsync(new TransportRequest(TransportRequestKind.BestEffortTevent, bestEffortTevent.TessageId, bestEffortTevent.Type, bestEffortTevent.Body, publisher: _instance),
                                       endPointAddress, cancellationToken).caf();
   }

   public async Task PostAsync(IReadOnlyList<(TransportTessage.Outgoing Tessage, long PredecessorSequenceNumber)> exactlyOnceTessages, EndpointAddress endPointAddress, CancellationToken cancellationToken) =>
      await _transportClient.SendAsync(new TransportRequest([..exactlyOnceTessages.Select(it => CreateExactlyOnceTessage(it.Tessage, it.PredecessorSequenceNumber))]), endPointAddress, cancellationToken).caf();

   TransportRequest.ExactlyOnceTessage CreateExactlyOnceTessage(TransportTessage.Outgoing tessage, long predecessorSequenceNumber)
   {
      Argument.Assert(tessage.TessageTypeEnum != TransportTessageType.BestEffortTevent);
      return new TransportRequest.ExactlyOnceTessage(tessage.TessageId, tessage.Type.CanonicalString, TransportRequest.GetPayloadTypeDescription(tessage.Type.Type), tessage.Body,
                                                     new DeliveryStreamPosition(_instance.Endpoint, tessage.DeliveryStreamSequenceNumber._assert().NotNull().Value, predecessorSequenceNumber));
   }
}
