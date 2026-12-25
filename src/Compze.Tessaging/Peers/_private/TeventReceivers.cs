using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Peers._internal;

namespace Compze.Tessaging.Peers._private;

class TeventReceivers
{
   internal TeventReceivers(IReadOnlyList<EndpointId> subscriberIds, IReadOnlyList<EndpointId> unadvertisedRequiredPeerIds)
   {
      SubscriberIds = subscriberIds;
      UnadvertisedRequiredPeerIds = unadvertisedRequiredPeerIds;
   }

   internal IReadOnlyList<EndpointId> SubscriberIds { get; }

   internal IReadOnlyList<EndpointId> UnadvertisedRequiredPeerIds { get; }
}
