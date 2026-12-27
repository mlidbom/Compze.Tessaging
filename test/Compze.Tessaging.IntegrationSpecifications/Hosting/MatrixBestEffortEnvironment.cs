using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Tests.Infrastructure.Matrix;

namespace Compze.Tessaging.IntegrationSpecifications.Hosting;

class MatrixBestEffortEnvironment : IEndpointEnvironment
{
   readonly Action<EndpointBuilder> _configureTopology;
   MatrixBestEffortEnvironment(Action<EndpointBuilder> configureTopology) => _configureTopology = configureTopology;

   internal static MatrixBestEffortEnvironment WithoutTopology() => new(_ => {});

   internal static MatrixBestEffortEnvironment WithDiscovery(IEndpointRegistry registry) => new(it => it.DiscoverEndpointsThrough(registry));

   internal static MatrixBestEffortEnvironment WithAnnouncement(IEndpointAddressAnnouncer announcer) => new(it => it.AnnounceAddressTo(announcer));

   internal static MatrixBestEffortEnvironment WithAnnouncementAndDiscovery(IEndpointAddressAnnouncer announcer, IEndpointRegistry registry) =>
      new(it => it.AnnounceAddressTo(announcer).DiscoverEndpointsThrough(registry));

   internal static MatrixBestEffortEnvironment WithRegistryParticipation<TRegistry>(TRegistry registry) where TRegistry : IEndpointRegistry, IEndpointAddressAnnouncer =>
      new(it => it.ParticipateIn(registry));

   public void Configure(EndpointBuilder endpointBuilder)
   {
      endpointBuilder.ConfigureTransport(registrar => registrar.RegisterMatrixEndpointTransport());
      _configureTopology(endpointBuilder);
   }

   public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) {} //Deliberately configures no database: this environment is for best-effort endpoints, which have none. Building an exactly-once endpoint in it throws, because its domain database isn't declared.
}
