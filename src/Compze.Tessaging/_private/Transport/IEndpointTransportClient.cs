using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Transport;

interface IEndpointTransportClient
{
   Task<string> SendAsync(TransportRequest request, EndpointAddress address, CancellationToken cancellationToken = default);

   string Send(TransportRequest request, EndpointAddress address, CancellationToken cancellationToken = default);
}
