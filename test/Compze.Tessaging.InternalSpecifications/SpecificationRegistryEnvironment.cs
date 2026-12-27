using Compze.Tests.Infrastructure.Matrix;
using Compze.Hosting.SameMachine;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;

namespace Compze.Tessaging.InternalSpecifications;

class SpecificationRegistryEnvironment : IEndpointEnvironment
{
   readonly InterprocessEndpointRegistry _registry;
   internal SpecificationRegistryEnvironment(InterprocessEndpointRegistry registry) => _registry = registry;

   public void Configure(EndpointBuilder endpointBuilder)
   {
      endpointBuilder.ConfigureTransport(registrar => registrar.RegisterMatrixEndpointTransport());
      endpointBuilder.ParticipateIn(_registry);
   }

   public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) {}
}
