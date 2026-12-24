using Compze.Tessaging._private.Routing;
using Compze.Tessaging.Typermedia.Client;

namespace Compze.Tessaging._private.HandlerAvailability;

///<summary>Waits for the one endpoint that handles the tessage's type.</summary>
sealed class SoleHandlerRouteWait : TypermediaRouteWait
{
   internal SoleHandlerRouteWait(Type tessageType, ITypermediaRouter router, HandlerAvailabilityTimeout timeout, TimeProvider clock, HandlerWaitEndReason stopReason)
      : base(tessageType, router, timeout, clock, stopReason) {}

   protected override IReadOnlyList<TypermediaRoute> SelectUsableRoutes(IReadOnlyList<TypermediaRoute> liveRoutes) => liveRoutes;

   protected override Exception CreateException(HandlerWaitEndReason waitEndReason) =>
      LiveRoutes.Count == 0
         ? NoHandlerForTypermediaTypeException.FromMissingRoute(TessageType, KnownHandlerIds, waitEndReason, Router.FailedConnections, Router.RegistryFailure)
         : MultipleHandlersForTypermediaTypeException.FromAmbiguousRoutes(TessageType, [..LiveRoutes.Select(route => route.HandlerEndpointId)], waitEndReason);
}
