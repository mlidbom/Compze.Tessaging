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

   ///<summary>Becomes true when each endpoint that was registered at the start has been connected to or has failed, and then stays true.</summary>
   bool HasConnectedToRegisteredEndpoints { get; }

   void CloseTypermediaRoutes();

   void CloseTypermediaRoute(TypermediaRoute route, PeerExchangeFailedException rejection);

   void SuspendTypermediaRoute(TypermediaRoute route, PeerExchangeFailedException failure);

   bool HasLiveConnectionTo(EndpointId endpointId);

   IReadOnlyList<TypermediaRoute> GetTypermediaRoutes(Type tessageType);

   IReadOnlyList<EndpointId> GetKnownHandlerIds(Type tessageType);

   IReadOnlyDictionary<EndpointAddress, Exception> FailedConnections { get; }

   Exception? FindCallBlockingFailure(EndpointId endpointId);

   ///<summary>Always null for the router of an endpoint, where a failure of the registry is fatal.</summary>
   Exception? RegistryFailure { get; }

   Task<bool> TryAwaitRoutingConditionAsync(Func<bool> condition, WaitTimeout timeout, CancellationToken cancellationToken = default);

   bool TryAwaitRoutingCondition(Func<bool> condition, WaitTimeout timeout, CancellationToken cancellationToken = default);
}
