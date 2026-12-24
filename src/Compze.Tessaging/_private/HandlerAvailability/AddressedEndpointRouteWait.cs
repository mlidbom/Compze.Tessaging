using Compze.Tessaging._private.Routing;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Typermedia.Client;

namespace Compze.Tessaging._private.HandlerAvailability;

///<summary>Waits for the endpoint the tessage is addressed to, whichever other endpoints handle its type.</summary>
sealed class AddressedEndpointRouteWait : TypermediaRouteWait
{
   readonly EndpointId _endpoint;
   bool _isConnected;

   internal AddressedEndpointRouteWait(IEndpointAddressedTypermediaTessage tessage, ITypermediaRouter router, HandlerAvailabilityTimeout timeout, TimeProvider clock, HandlerWaitEndReason stopReason)
      : base(tessage.GetType(), router, timeout, clock, stopReason) => _endpoint = tessage.Endpoint;

   protected override void LookForRoutes()
   {
      _isConnected = Router.HasLiveConnectionTo(_endpoint);
      base.LookForRoutes();
   }

   protected override IReadOnlyList<TypermediaRoute> SelectUsableRoutes(IReadOnlyList<TypermediaRoute> liveRoutes) =>
      [..liveRoutes.Where(route => route.HandlerEndpointId == _endpoint)];

   protected override Exception CreateException(HandlerWaitEndReason waitEndReason) =>
      _isConnected
         ? NoHandlerForTypermediaTypeException.FromConnectedAddressedEndpointWithoutHandler(TessageType, _endpoint, waitEndReason, Router.FailedConnections, Router.RegistryFailure)
         : KnownHandlerIds.Contains(_endpoint)
            ? CreateHandlerUnavailableException([_endpoint], waitEndReason)
            : NoHandlerForTypermediaTypeException.FromUnknownAddressedEndpoint(TessageType, _endpoint, waitEndReason, Router.FailedConnections, Router.RegistryFailure);
}
