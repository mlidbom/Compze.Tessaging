using Compze.Tessaging._private.Routing;
using Compze.Tessaging.TessageBus.Exceptions;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Exceptions;
using Compze.Tessaging.TessageBus._private.TessageHandling.Dispatching;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging._private.HandlerAvailability;

interface IHandlerAvailability
{
   ITypermediaRouteWait CreateTypermediaRouteWait(ITypermediaTessage tessage);

   Task<EndpointId> AwaitBindableReceiverAsync(Type tommandType, CancellationToken cancellationToken);

   EndpointId AwaitBindableReceiver(Type tommandType, CancellationToken cancellationToken);

   Task AwaitHandlersAsync(ReadinessTypes readinessTypes, TimeSpan? timeout, CancellationToken cancellationToken);
}
