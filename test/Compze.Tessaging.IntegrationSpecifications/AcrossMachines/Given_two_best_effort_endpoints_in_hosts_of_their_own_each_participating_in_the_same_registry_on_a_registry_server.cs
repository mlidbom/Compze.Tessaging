using System.Text.Json.Serialization;
using System.Net;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Hosting;
using Compze.Hosting.AcrossMachines;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tessaging.IntegrationSpecifications.Hosting;

// ReSharper disable InconsistentNaming for testing
#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.AcrossMachines;

public class Given_two_best_effort_endpoints_in_hosts_of_their_own_each_participating_in_the_same_registry_on_a_registry_server : UniversalTestBase
{
   const string RegistryName = "the registry both hosts open";

   readonly EndpointRegistryServer _server = EndpointRegistryServer.StartListeningAt(new IPEndPoint(IPAddress.Loopback, port: 0));
   readonly NetworkEndpointRegistry _requesterRegistry;
   readonly NetworkEndpointRegistry _responderRegistry;
   readonly IEndpointHost _requesterHost;
   readonly IEndpointHost _responderHost;
   readonly BestEffortEndpoint _requestingEndpoint;

   public Given_two_best_effort_endpoints_in_hosts_of_their_own_each_participating_in_the_same_registry_on_a_registry_server()
   {
      _requesterRegistry = NetworkEndpointRegistry.Open(RegistryName, _server.Address);
      _responderRegistry = NetworkEndpointRegistry.Open(RegistryName, _server.Address);

      _requesterHost = EndpointHost.Production.Create(() => TestEnv.DIContainer.CreateTestingContainerBuilder(), MatrixBestEffortEnvironment.WithRegistryParticipation(_requesterRegistry));
      _requestingEndpoint = _requesterHost.RegisterEndpoint(new RequestingEndpointDeclaration());

      _responderHost = EndpointHost.Production.Create(() => TestEnv.DIContainer.CreateTestingContainerBuilder(), MatrixBestEffortEnvironment.WithRegistryParticipation(_responderRegistry));
      _responderHost.RegisterEndpoint(new RespondingEndpointDeclaration());
   }

   protected override async Task InitializeAsyncInternal()
   {
      await _requesterHost.StartAsync();
      await _responderHost.StartAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _requesterHost.DisposeAsync();
      await _responderHost.DisposeAsync();
      await _requesterRegistry.DisposeAsync();
      await _responderRegistry.DisposeAsync();
      await _server.DisposeAsync();
   }

   [PCT] public void the_endpoint_in_the_other_host_responds_to_the_tuery() =>
      _requestingEndpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteInIsolatedScope(scope => scope.Resolve<IRemotableTypermediaNavigator>().Get(new ResponderIdentityTuery()))
                     .ResponderName.Must().Be(RespondingEndpointDeclaration.Name);

   class RequestingEndpointDeclaration : BestEffortEndpointDeclaration<RequestingEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "RegistryRequester";
      public static EndpointId Id { get; } = new(Guid.Parse("6B2E8F14-9C37-4D5A-A1E0-73F4C8D25B96"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();
   }

   class RespondingEndpointDeclaration : BestEffortEndpointDeclaration<RespondingEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "RegistryResponder";
      public static EndpointId Id { get; } = new(Guid.Parse("E47A1D63-5F08-4B92-8C3E-0A9D6B17F452"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle
         .ForTuery((ResponderIdentityTuery _) => new ResponderIdentity(responderName: Name));
   }

   protected internal class ResponderIdentityTuery : Remotable.NonTransactional.Tueries.Tuery<ResponderIdentity>;

   protected internal class ResponderIdentity(string responderName)
   {
      [JsonPropertyName("AnsweredBy")] public string ResponderName { get; private set; } = responderName;
   }
}
