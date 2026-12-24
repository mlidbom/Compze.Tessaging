using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tests.Infrastructure.Matrix;

namespace Compze.Tessaging.Specifications.BestEffort;

sealed class DiscoveryEnvironment : IEndpointEnvironment
{
   readonly IEndpointRegistry? _registry;

   ///<param name="discovery">Null for an endpoint that discovers no other.</param>
   internal DiscoveryEnvironment(ControlledEndpointDiscovery? discovery = null) => _registry = discovery?.Registry;
   internal DiscoveryEnvironment(IEndpointRegistry registry) => _registry = registry;

   public void Configure(EndpointBuilder builder)
   {
      builder.ConfigureTransport(it => it.RegisterMatrixEndpointTransport());
      if(_registry != null) builder.DiscoverEndpointsThrough(_registry);
   }

   public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder builder) =>
      builder.ConfigurePersistence(it => it.RegisterMatrixEndpointPersistence(builder.Configuration.Id.ToString()));
}
