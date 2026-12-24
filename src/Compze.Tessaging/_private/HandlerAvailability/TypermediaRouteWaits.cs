using Compze.Tessaging._private.Routing;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging._private.HandlerAvailability;

///<summary>Creates the waiting of every call that one navigator makes, for the endpoint that the call goes to: the navigator of an endpoint or that of a<br/>
/// <see cref="Typermedia.Client.TypermediaClient"/>.</summary>
sealed class TypermediaRouteWaits
{
   readonly ITypermediaRouter _router;
   readonly HandlerAvailabilityTimeout _timeout;
   readonly TimeProvider _clock;
   readonly HandlerWaitEndReason _stopReason;

   ///<param name="router">Knows the connected endpoints.</param>
   ///<param name="timeout">How long a call waits at most.</param>
   ///<param name="clock">Measures the timeout.</param>
   ///<param name="stopReason">Why a call stops waiting once <see cref="ITypermediaRouter.IsStopRequested"/> is true.</param>
   internal TypermediaRouteWaits(ITypermediaRouter router, HandlerAvailabilityTimeout timeout, TimeProvider clock, HandlerWaitEndReason stopReason)
   {
      _router = router;
      _timeout = timeout;
      _clock = clock;
      _stopReason = stopReason;
   }

   ///<summary>Creates the waiting, for one call, for the connected endpoint that <paramref name="tessage"/> goes to.</summary>
   internal ITypermediaRouteWait Create(ITypermediaTessage tessage) =>
      tessage is IEndpointAddressedTypermediaTessage addressed
         ? new AddressedEndpointRouteWait(addressed, _router, _timeout, _clock, _stopReason)
         : new SoleHandlerRouteWait(tessage.GetType(), _router, _timeout, _clock, _stopReason);
}
