using System.Net;
using Compze.Internals.Contracts.Exceptions;
using Compze.DependencyInjection.Abstractions;
using Compze.Hosting;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Transport.Tcp;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

// ReSharper disable InconsistentNaming for testing
#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Hosting;

public class An_endpoint_declaring_the_TCP_transport : UniversalTestBase
{
   readonly IEndpointHost _host = EndpointHost.Production.Create(() => TestEnv.DIContainer.CreateTestingContainerBuilder());

   protected override async Task DisposeAsyncInternal() => await _host.DisposeAsync();

   public class to_listen_on_the_loopback_address : An_endpoint_declaring_the_TCP_transport
   {
      readonly BestEffortEndpoint _endpoint;
      readonly BestEffortEndpoint _secondLoopbackEndpoint;

      public to_listen_on_the_loopback_address()
      {
         var loopbackEnvironment = new TcpTransportEnvironment(listenAddress: IPAddress.Loopback);
         _endpoint = _host.RegisterEndpoint(new FirstEndpointDeclaration(), loopbackEnvironment);
         _secondLoopbackEndpoint = _host.RegisterEndpoint(new SecondEndpointDeclaration(), loopbackEnvironment);
      }

      protected override async Task InitializeAsyncInternal() => await _host.StartAsync();

      [PCT] public void once_started_its_address_has_the_scheme_compze_tcp() => _endpoint.Address!.Uri.Scheme.Must().Be("compze.tcp");

      [PCT] public void once_started_its_address_names_the_loopback_address() => _endpoint.Address!.Uri.Host.Must().Be(IPAddress.Loopback.ToString());

      [PCT] public void once_started_its_address_names_a_port_the_operating_system_picked() => _endpoint.Address!.Uri.Port.Must().BeGreaterThan(0);

      [PCT] public void another_endpoint_declaring_the_same_address_listens_at_a_port_of_its_own() =>
         _secondLoopbackEndpoint.Address!.Uri.Port.Must().NotBe(_endpoint.Address!.Uri.Port);
   }

   public class to_listen_on_an_address_that_stands_for_every_network_interface : An_endpoint_declaring_the_TCP_transport
   {
      [PCT] public void building_it_is_rejected_for_the_IPv4_address() =>
         Invoking(() => _host.RegisterEndpoint(new FirstEndpointDeclaration(), new TcpTransportEnvironment(listenAddress: IPAddress.Any)))
           .Must().Throw<ArgumentAssertionFailedException>()
           .Which.Message.Must().Contain("every network interface");

      [PCT] public void building_it_is_rejected_for_the_IPv6_address() =>
         Invoking(() => _host.RegisterEndpoint(new FirstEndpointDeclaration(), new TcpTransportEnvironment(listenAddress: IPAddress.IPv6Any)))
           .Must().Throw<ArgumentAssertionFailedException>()
           .Which.Message.Must().Contain("every network interface");
   }

   class TcpTransportEnvironment : IEndpointEnvironment
   {
      readonly IPAddress _listenAddress;
      internal TcpTransportEnvironment(IPAddress listenAddress) => _listenAddress = listenAddress;

      public void Configure(EndpointBuilder endpointBuilder) => endpointBuilder
         .TcpEndpointTransport(_listenAddress);

      public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) {} //Never called: the specification's endpoints are best-effort endpoints, which have no domain database.
   }

   class FirstEndpointDeclaration : BestEffortEndpointDeclaration<FirstEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "FirstEndpointDeclaringTheTcpTransport";
      public static EndpointId Id { get; } = new(Guid.Parse("0C1F7B56-3A4E-4D0B-9E0D-6A5B7C1E2F31"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();
   }

   class SecondEndpointDeclaration : BestEffortEndpointDeclaration<SecondEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "SecondEndpointDeclaringTheTcpTransport";
      public static EndpointId Id { get; } = new(Guid.Parse("7E2D9A14-5B6C-4F3A-8D21-9C0E4B7A6F52"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();
   }
}
