using Compze.Tessaging._private.Routing;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging._private.HandlerAvailability;

sealed class TypermediaRouteWaitFactory
{
   readonly ITypermediaRouter _router;
   readonly HandlerAvailabilityTimeout _timeout;
   readonly TimeProvider _clock;
   readonly HandlerWaitEndReason _stopReason;

   internal TypermediaRouteWaitFactory(ITypermediaRouter router, HandlerAvailabilityTimeout timeout, TimeProvider clock, HandlerWaitEndReason stopReason)
   {
      _router = router;
      _timeout = timeout;
      _clock = clock;
      _stopReason = stopReason;
   }

   internal ITypermediaRouteWait Create(ITypermediaTessage tessage) =>
      tessage is IEndpointAddressedTypermediaTessage addressedTessage
         ? new AddressedEndpointRouteWait(addressedTessage, _router, _timeout, _clock, _stopReason)
         : new SoleHandlerRouteWait(tessage.GetType(), _router, _timeout, _clock, _stopReason);
}
