namespace Compze.Tessaging.Endpoints.Discovery._internal;

interface ICancellableEndpointRegistry : IEndpointRegistry
{
   IEnumerable<EndpointAddress> ReadServerEndpointAddresses(CancellationToken cancellationToken);
}
