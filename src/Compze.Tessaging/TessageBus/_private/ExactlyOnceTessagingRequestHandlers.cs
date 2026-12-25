using Compze.Internals.Contracts;
using Compze.TypeIdentifiers;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Threading.Tasks;
using Compze.Tessaging.TessageBus._private.Inbox;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.TessageBus._private;

static class ExactlyOnceTessagingRequestHandlersRegistrar
{
   public static IComponentRegistrar ExactlyOnceTessagingRequestHandlers(this IComponentRegistrar registrar)
      => registrar.Register(_private.ExactlyOnceTessagingRequestHandlers.RegisterWith);
}

class ExactlyOnceTessagingRequestHandlers : ITransportRequestHandlerContribution
{
   public static void RegisterWith(IComponentRegistrar registrar) =>
      registrar.Register(
         Singleton.ForSet<ITransportRequestHandlerContribution>()
                  .CreatedBy((IInbox inbox, TessagingSerializer serializer, ITypeMap typeMap, ReceivedTessageTypes receivedTessageTypes)
                                => new ExactlyOnceTessagingRequestHandlers(inbox, serializer, typeMap, receivedTessageTypes)));

   public IReadOnlyDictionary<TransportRequestKind, TransportRequestHandler> RequestHandlers { get; }

   ExactlyOnceTessagingRequestHandlers(IInbox inbox, TessagingSerializer serializer, ITypeMap typeMap, ReceivedTessageTypes receivedTessageTypes)
   {
      RequestHandlers = new Dictionary<TransportRequestKind, TransportRequestHandler>
      {
         [TransportRequestKind.ExactlyOnceTessages] = ReceiveIntoInboxAsync
      };

      return;

      async Task<string> ReceiveIntoInboxAsync(TransportRequest request, RemoteCallLifetime? call, CancellationToken endpointForcedStop)
      {
         var tessages = request.ExactlyOnceTessages._assert().NotNull();
         foreach(var tessage in tessages) receivedTessageTypes.AssertTessageTypeMapped(tessage);
         await inbox.ReceiveAsync([..tessages.Select(CreateIncomingTessage)]).caf();
         return "";
      }

      TransportTessage.Incoming CreateIncomingTessage(TransportRequest.ExactlyOnceTessage tessage) =>
         new(tessage.Body, tessage.TypeIdString, tessage.TessageId, typeMap, serializer, tessage.DeliveryStreamPosition);
   }
}
