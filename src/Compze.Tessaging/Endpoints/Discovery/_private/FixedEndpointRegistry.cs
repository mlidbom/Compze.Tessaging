using Compze.Internals.Contracts;

namespace Compze.Tessaging.Endpoints.Discovery._private;

sealed class FixedEndpointRegistry : IEndpointRegistry
{
   readonly IReadOnlyList<EndpointAddress> _addresses;

   internal FixedEndpointRegistry(IReadOnlyList<EndpointAddress> addresses)
   {
      Argument.Assert(addresses.Count > 0, $"A registry with no addresses would never list an endpoint: give it at least one {nameof(EndpointAddress)}.");
      _addresses = [..addresses];
   }

   public IEnumerable<EndpointAddress> ServerEndpointAddresses => _addresses;
}
