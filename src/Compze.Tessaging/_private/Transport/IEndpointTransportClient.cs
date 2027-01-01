namespace Compze.Tessaging._private.Transport;

interface IEndpointTransportClient
{
   Task<string> SendAsync(TransportRequest request, RequestDestination destination, CancellationToken cancellationToken = default);

   string Send(TransportRequest request, RequestDestination destination, CancellationToken cancellationToken = default);
}
