using System.Net;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Hosting.AcrossMachines;
using Compze.Hosting.SameMachine;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure;
using Compze.Tessaging.Tests.Infrastructure.Hosting;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tessaging.IntegrationSpecifications.Hosting;
using static Compze.Tessaging.IntegrationSpecifications.EndpointLifecycle.BestEffortEndpointInstances.EndpointInstances;

// ReSharper disable InconsistentNaming for testing
#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.EndpointLifecycle.BestEffortEndpointInstances;

public abstract class When_the_older_instance_stops_after_a_newer_instance_started_in_its_process : UniversalTestBase
{
   static readonly TimeSpan DiscoveryTimeout = TimeSpan.FromSeconds(30);

   readonly List<BestEffortEndpoint> _endpoints = [];
   BestEffortEndpoint _peer = null!;
   BestEffortEndpoint _olderInstance = null!;
   Uri _olderInstanceAddress = null!;
   Uri _newerInstanceAddress = null!;

   protected abstract IEndpointRegistryAndAnnouncer InstanceProcessRegistry { get; }

   protected abstract IEndpointRegistryAndAnnouncer PeerProcessRegistry { get; }

   protected override async Task InitializeAsyncInternal()
   {
      _peer = BuildRegistryParticipant(new EndpointInstances.PeerDeclaration(), PeerProcessRegistry);
      _olderInstance = BuildRegistryParticipant(new EndpointInstances.OlderInstanceDeclaration(), InstanceProcessRegistry);
      await _peer.StartAsync();
      await _olderInstance.StartAsync();
      _olderInstanceAddress = _olderInstance.Address!.Uri;
      await _peer.AwaitReadinessAsync(ReadinessTypes.From(typeof(EndpointInstances.RespondingInstanceTuery)), timeout: DiscoveryTimeout);

      var newerInstance = BuildRegistryParticipant(new EndpointInstances.NewerInstanceDeclaration(), InstanceProcessRegistry);
      await newerInstance.StartAsync();
      _newerInstanceAddress = newerInstance.Address!.Uri;
      await _olderInstance.Stopped.WaitAsync(DiscoveryTimeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

      await BuildRegistryParticipant(new AdditionalEndpointDeclaration(), InstanceProcessRegistry).StartAsync();
      await _peer.AwaitReadinessAsync(ReadinessTypes.From(typeof(AdditionalEndpointOnlyTuery)), timeout: DiscoveryTimeout);
   }

   BestEffortEndpoint BuildRegistryParticipant(IBestEffortEndpointDeclaration declaration, IEndpointRegistryAndAnnouncer registry)
   {
      var endpoint = declaration.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), MatrixBestEffortEnvironment.WithRegistryParticipation(registry));
      _endpoints.Add(endpoint);
      return endpoint;
   }

   protected override async Task DisposeAsyncInternal()
   {
      foreach(var endpoint in _endpoints) await endpoint.DisposeAsync().AsTask().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing); //Disposing the older instance throws the failure that stopped it.
   }

   protected TaskStatus OlderInstanceStopStatus => _olderInstance.Stopped.Status;

   protected IReadOnlyList<Uri> PeerRegistryAddresses => [..PeerProcessRegistry.ServerEndpointAddresses.Select(it => it.Uri)];

   protected bool ContainsNewerButNotOlderInstance(IReadOnlyList<Uri> addresses) => addresses.Contains(_newerInstanceAddress) && !addresses.Contains(_olderInstanceAddress);

   protected string GetRespondingInstance() =>
      _peer.ServiceLocator.Resolve<IScopeFactory>().ExecuteInIsolatedScope(scope => scope.Resolve<IRemotableTypermediaNavigator>().Get(new EndpointInstances.RespondingInstanceTuery())).ResponderName;

   public class with_an_InterprocessEndpointRegistry : When_the_older_instance_stops_after_a_newer_instance_started_in_its_process
   {
      readonly TemporaryEndpointRegistry _registry = new();
      readonly InterprocessEndpointRegistry _peerProcessRegistry;

      public with_an_InterprocessEndpointRegistry() => _peerProcessRegistry = _registry.OpenAnotherInstance();

      protected override IEndpointRegistryAndAnnouncer InstanceProcessRegistry => _registry.Registry;
      protected override IEndpointRegistryAndAnnouncer PeerProcessRegistry => _peerProcessRegistry;

      protected override async Task DisposeAsyncInternal()
      {
         await base.DisposeAsyncInternal();
         _peerProcessRegistry.Dispose();
         _registry.Dispose();
      }

      [PCT] public void the_older_instance_stops_on_a_fatal_failure() => OlderInstanceStopStatus.Must().Be(TaskStatus.Faulted);
      [PCT] public void the_peers_registry_lists_the_newer_instance_and_not_the_older() => PeerRegistryAddresses.Must().Satisfy(ContainsNewerButNotOlderInstance);
      [PCT] public void the_newer_instance_responds_to_the_peers_tuery() => GetRespondingInstance().Must().Be(NewerInstance);
   }

   public class with_a_NetworkEndpointRegistry : When_the_older_instance_stops_after_a_newer_instance_started_in_its_process
   {
      const string RegistryName = "the registry the processes share";

      readonly EndpointRegistryServer _server = EndpointRegistryServer.StartListeningAt(new IPEndPoint(IPAddress.Loopback, port: 0));
      readonly NetworkEndpointRegistry _instanceProcessRegistry;
      readonly NetworkEndpointRegistry _peerProcessRegistry;

      public with_a_NetworkEndpointRegistry()
      {
         _instanceProcessRegistry = NetworkEndpointRegistry.Open(RegistryName, _server.Address);
         _peerProcessRegistry = NetworkEndpointRegistry.Open(RegistryName, _server.Address);
      }

      protected override IEndpointRegistryAndAnnouncer InstanceProcessRegistry => _instanceProcessRegistry;
      protected override IEndpointRegistryAndAnnouncer PeerProcessRegistry => _peerProcessRegistry;

      protected override async Task DisposeAsyncInternal()
      {
         await base.DisposeAsyncInternal();
         await _peerProcessRegistry.DisposeAsync();
         await _instanceProcessRegistry.DisposeAsync();
         await _server.DisposeAsync();
      }

      [PCT] public void the_older_instance_stops_on_a_fatal_failure() => OlderInstanceStopStatus.Must().Be(TaskStatus.Faulted);
      [PCT] public void the_peers_registry_lists_the_newer_instance_and_not_the_older() => PeerRegistryAddresses.Must().Satisfy(ContainsNewerButNotOlderInstance);
      [PCT] public void the_newer_instance_responds_to_the_peers_tuery() => GetRespondingInstance().Must().Be(NewerInstance);
   }

   public sealed class AdditionalEndpointDeclaration : BestEffortEndpointDeclaration<AdditionalEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "AnotherEndpointOfTheInstancesProcess";
      public static EndpointId Id { get; } = new(Guid.Parse("8e2d64b1-7c35-4a9f-b0e8-31f5c97a6d42"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle
         .ForTuery((AdditionalEndpointOnlyTuery _) => new EndpointInstances.InstanceResponse(responderName: Name));
   }

   public class AdditionalEndpointOnlyTuery : Remotable.NonTransactional.Tueries.Tuery<EndpointInstances.InstanceResponse>;
}
