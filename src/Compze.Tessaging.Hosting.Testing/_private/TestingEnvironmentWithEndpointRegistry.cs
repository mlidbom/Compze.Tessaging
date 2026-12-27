using Compze.Hosting.SameMachine;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;

namespace Compze.Tessaging.Hosting.Testing._private;

sealed class TestingEnvironmentWithEndpointRegistry : IEndpointEnvironment
{
   readonly IEndpointEnvironment _environmentWithoutRegistry;
   readonly InterprocessEndpointRegistry _endpointRegistry;
   readonly HashSet<EndpointId> _participatingEndpointIds = [];

   internal TestingEnvironmentWithEndpointRegistry(IEndpointEnvironment environmentWithoutRegistry, InterprocessEndpointRegistry endpointRegistry)
   {
      _environmentWithoutRegistry = environmentWithoutRegistry;
      _endpointRegistry = endpointRegistry;
   }

   public void Configure(EndpointBuilder endpointBuilder)
   {
      _environmentWithoutRegistry.Configure(endpointBuilder);
      endpointBuilder.ParticipateIn(_endpointRegistry);
      _participatingEndpointIds.Add(endpointBuilder.Configuration.Id);
   }

   public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) => _environmentWithoutRegistry.ConfigureDomainDatabase(endpointBuilder);

   internal bool IsRegistryParticipant(Endpoint endpoint) => _participatingEndpointIds.Contains(endpoint.Id);
}
