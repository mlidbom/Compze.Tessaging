using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Routing;

interface IDiscoveredEndpoints
{
   IReadOnlyList<EndpointAddress> SelectAddressesToAsk(IReadOnlyList<EndpointAddress> candidates, IReadOnlySet<EndpointAddress> failedAddresses);

   Task DropUnregisteredAsync(IReadOnlySet<EndpointAddress> registeredAddresses);

   Task ConnectAsync(EndpointDiscovery.Answer answer, CancellationToken cancellationToken);
}
