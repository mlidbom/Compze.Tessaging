using Compze.DependencyInjection.Abstractions;
using Compze.Hosting.SameMachine;
using Compze.Internals.Testing;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tessaging.Tests.Infrastructure.Hosting;
using Compze.Tessaging.Tests.Infrastructure.Matrix;

namespace Compze.Tessaging.IntegrationSpecifications.EndpointLifecycle;

public abstract class EndpointStartSpecification : UniversalTestBase
{
   protected static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(30);

   readonly TemporaryEndpointRegistry _registry = new();
   readonly List<ExactlyOnceEndpoint> _endpoints = [];

   protected IDependencyInjectionContainer RootContainer { get; } = TestEnv.DIContainer.CreateTestingContainerBuilder()
                                                                           ._mutate(it => it.Registrar.RegisterMatrixDbPoolIfNeeded())
                                                                           .Build();

   protected InterprocessEndpointRegistry Registry => _registry.Registry;

   protected IReadOnlyList<EndpointAddress> AnnouncedAddresses => [..Registry.ServerEndpointAddresses];

   protected InterprocessEndpointRegistry OpenRegistryInstance() => _registry.OpenAnotherInstance();

   protected override async Task DisposeAsyncInternal()
   {
      foreach(var endpoint in Enumerable.Reverse(_endpoints)) await endpoint.DisposeAsync();
      await RootContainer.DisposeAsync();
      _registry.Dispose();
   }

   protected ExactlyOnceEndpoint CreateDiscoverer() => CreateEndpoint(new Discoverer(), DiscovererEnvironment);

   protected ExactlyOnceEndpoint CreateAnnouncer() => CreateEndpoint(new Announcer(), AnnouncerEnvironment);

   protected ExactlyOnceEndpoint CreateEndpoint(IExactlyOnceEndpointDeclaration declaration, IEndpointEnvironment environment)
   {
      var endpoint = declaration.Build(RootContainer.CreateCloneContainerBuilder(), environment);
      _endpoints.Add(endpoint);
      return endpoint;
   }

   protected IEndpointEnvironment DiscovererEnvironment => new MatrixEndpointEnvironment(it => it.ParticipateIn(Registry));
   protected IEndpointEnvironment AnnouncerEnvironment => new MatrixEndpointEnvironment(it => it.AnnounceAddressTo(Registry));

   protected static async Task<TaskStatus> GetStartupStatusAsync(Task startTask)
   {
      await startTask.WaitAsync(StartupTimeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
      return startTask.Status;
   }

   protected sealed class MatrixEndpointEnvironment : IEndpointEnvironment
   {
      readonly Action<EndpointBuilder> _configureTopology;
      internal MatrixEndpointEnvironment(Action<EndpointBuilder> configureTopology) => _configureTopology = configureTopology;

      public void Configure(EndpointBuilder endpointBuilder)
      {
         endpointBuilder.ConfigureTransport(registrar => registrar.RegisterMatrixEndpointTransport());
         _configureTopology(endpointBuilder);
      }

      public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) =>
         endpointBuilder.ConfigurePersistence(registrar => registrar.RegisterMatrixEndpointPersistence(endpointBuilder.Configuration.Id.ToString()));
   }

   protected sealed class Discoverer : ExactlyOnceEndpointDeclaration<Discoverer>, IEndpointIdentity
   {
      public static string Name => nameof(Discoverer);
      public static EndpointId Id { get; } = new(Guid.Parse("5d0f6c1e-93a4-4b1f-8e27-c4a9d2f60b13"));
   }

   protected sealed class Announcer : ExactlyOnceEndpointDeclaration<Announcer>, IEndpointIdentity
   {
      public static string Name => nameof(Announcer);
      public static EndpointId Id { get; } = new(Guid.Parse("a8e3b742-1f6d-4c95-b0d8-5e7f19c2a6d4"));
   }
}
