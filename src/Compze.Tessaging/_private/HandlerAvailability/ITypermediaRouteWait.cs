using Compze.Tessaging._private.Routing;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.Typermedia.Client;

namespace Compze.Tessaging._private.HandlerAvailability;

interface ITypermediaRouteWait
{
   Task<TypermediaRoute> AwaitRouteAsync(CancellationToken cancellationToken);

   TypermediaRoute AwaitRoute(CancellationToken cancellationToken);

   void CloseRoute(TypermediaRoute route, PeerExchangeFailedException rejection);

   void SuspendRoute(TypermediaRoute route, PeerExchangeFailedException failure);

   void ResumeAfterLostConnection(PeerExchangeFailedException lostConnection);
}
