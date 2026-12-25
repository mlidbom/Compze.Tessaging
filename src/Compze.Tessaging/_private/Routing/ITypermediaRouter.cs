using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Threading;

namespace Compze.Tessaging._private.Routing;

interface ITypermediaRouter
{
   void OnStopRequested();

   bool IsStopRequested { get; }

   bool HasConnectedToRegisteredEndpoints { get; }

   void CloseTypermediaRoutes();

   void CloseTypermediaRoute(TypermediaRoute route, PeerExchangeFailedException rejection);

   void SuspendTypermediaRoute(TypermediaRoute route, PeerExchangeFailedException failure);

   bool HasLiveConnectionTo(EndpointId endpointId);

   IReadOnlyList<TypermediaRoute> GetTypermediaRoutes(Type tessageType);

   IReadOnlyList<EndpointId> GetKnownHandlerIds(Type tessageType);

   IReadOnlyDictionary<EndpointAddress, Exception> FailedConnections { get; }

   Exception? FindCallBlockingFailure(EndpointId endpointId);

   Exception? RegistryFailure { get; }

   Task<bool> TryAwaitRoutingConditionAsync(Func<bool> condition, WaitTimeout timeout, CancellationToken cancellationToken = default);

   bool TryAwaitRoutingCondition(Func<bool> condition, WaitTimeout timeout, CancellationToken cancellationToken = default);
}
