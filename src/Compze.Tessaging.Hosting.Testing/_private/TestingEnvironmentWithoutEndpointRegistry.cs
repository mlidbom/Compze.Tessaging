using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;

namespace Compze.Tessaging.Hosting.Testing._private;

sealed class TestingEnvironmentWithoutEndpointRegistry : IEndpointEnvironment
{
   readonly TessagesInFlightTracker _tessagesInFlightTracker;
   readonly Action<IComponentRegistrar> _registerTransport;
   readonly Action<ExactlyOnceEndpointBuilder>? _configureDomainDatabase;

   internal TestingEnvironmentWithoutEndpointRegistry(TessagesInFlightTracker tessagesInFlightTracker, Action<IComponentRegistrar> registerTransport,
                                                              Action<ExactlyOnceEndpointBuilder>? configureDomainDatabase)
   {
      _tessagesInFlightTracker = tessagesInFlightTracker;
      _registerTransport = registerTransport;
      _configureDomainDatabase = configureDomainDatabase;
   }

   public void Configure(EndpointBuilder endpointBuilder)
   {
      endpointBuilder.UseTessagesInFlightTracker(_tessagesInFlightTracker);
      endpointBuilder.ConfigureTransport(_registerTransport);
   }

   public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) => _configureDomainDatabase?.Invoke(endpointBuilder);
}
