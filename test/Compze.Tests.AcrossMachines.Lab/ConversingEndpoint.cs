using System.Diagnostics;
using System.Net;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.DependencyInjection.Microsoft;
using Compze.Hosting;
using Compze.Hosting.AcrossMachines;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Transport.Tcp;
using Compze.Tessaging.Typermedia;
using Compze.TypeIdentifiers.DependencyInjection;

namespace Compze.Tests.AcrossMachines.Lab;

static class ConversingEndpoint
{
   static readonly TimeSpan DiscoveryTimeout = TimeSpan.FromMinutes(5);

   public static async Task RunConversationAsync(IPEndPoint registryServerAddress, ConversationOptions options)
   {
      await using var registryServer = EndpointRegistryServer.StartListeningAt(registryServerAddress);
      LabReport.WriteLine($"the registry server listens at {registryServer.Address} in {System.Environment.MachineName}");
      await using var registry = NetworkEndpointRegistry.Open(LabRegistry.Name, registryServer.Address);

      var host = EndpointHost.Production.Create(() => new MicrosoftContainerBuilder());
      await using(host)
      {
         var endpoint = host.RegisterEndpoint(new Declaration(), new Environment(listenAddress: registryServerAddress.Address, registry));
         await host.StartAsync();

         var discoveryTimer = Stopwatch.StartNew();
         await endpoint.AwaitReadinessAsync(ReadinessTypes.From(typeof(RemoteLabTuery)), timeout: DiscoveryTimeout);
         LabReport.WriteLine($"found the lab endpoint through the registry in {LabReport.FormatElapsedMilliseconds(discoveryTimer)} ms");

         await new Conversation(endpoint.ServiceLocator.Resolve<IRemotableTypermediaNavigator>(), options).RunAsync();
      }
   }

   class Declaration : BestEffortEndpointDeclaration<ConversingEndpointIdentity>
   {
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMappedTypesFromAssemblyContaining<RemoteLabTuery>();
   }

   class Environment : IEndpointEnvironment
   {
      readonly IPAddress _listenAddress;
      readonly NetworkEndpointRegistry _registry;

      internal Environment(IPAddress listenAddress, NetworkEndpointRegistry registry)
      {
         _listenAddress = listenAddress;
         _registry = registry;
      }

      public void Configure(EndpointBuilder endpointBuilder) => endpointBuilder
         .TcpEndpointTransport(_listenAddress)
         .ParticipateIn(_registry);

      public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) {} //Never called: the conversing endpoint is a best-effort endpoint, which has no domain database.
   }
}
