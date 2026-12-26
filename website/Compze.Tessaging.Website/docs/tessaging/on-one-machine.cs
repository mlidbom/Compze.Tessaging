// ReSharper disable All

#region usings
using System.Diagnostics;
using System.Net;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.DependencyInjection.Microsoft;
using Compze.Hosting;
using Compze.Hosting.AcrossMachines;
using Compze.Hosting.SameMachine;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Transport.NamedPipes;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.Typermedia.Client;
using Compze.TypeIdentifiers.DependencyInjection;
#endregion

#pragma warning disable // Documentation example code: deliberately illustrative, not production code.

namespace Compze.Tessaging.Documentation.OnOneMachine;

#region tapi
//In the tapi, an assembly that both processes reference.
public sealed class DesktopEndpoint : IEndpointIdentity
{
   public static string Name => "Desktop";
   public static EndpointId Id { get; } = new(Guid.Parse("3B8E1F42-C6D9-4A57-8E20-F1A93C5D7B64"));
}

public sealed class IndexerEndpoint : IEndpointIdentity
{
   public static string Name => "Indexer";
   public static EndpointId Id { get; } = new(Guid.Parse("C5A04D93-17E2-4B8F-A639-0D72E8B4F1C6"));
}

public interface IIndexingProgressed : IRemotableTevent
{
   int FilesIndexed { get; }
}

public class IndexingProgressed(int filesIndexed) : IIndexingProgressed
{
   public int FilesIndexed { get; private set; } = filesIndexed;
}

public class ShowDesktopTommand : Remotable.NonTransactional.Tommands.TypermediaTommand;
#endregion

#region environment
class DesktopSuiteEnvironment : IEndpointEnvironment
{
   readonly InterprocessEndpointRegistry _registry;

   public DesktopSuiteEnvironment(InterprocessEndpointRegistry registry) => _registry = registry;

   public void Configure(EndpointBuilder endpointBuilder) => endpointBuilder
      .NamedPipeEndpointTransport()
      .ParticipateIn(_registry);

   //Called only for exactly-once endpoints. This application has none, so it needs no database.
   public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) =>
      throw new NotSupportedException("The desktop suite's endpoints are all best-effort endpoints.");
}
#endregion

#region desktop_process
class DesktopEndpointDeclaration : BestEffortEndpointDeclaration<DesktopEndpoint>
{
   protected override void RegisterComponents(IComponentRegistrar registrar) => registrar
      .RequireMappedTypesFromAssemblyContaining<IIndexingProgressed>();

   protected override void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle) => handle
      .ForTevent((IIndexingProgressed progressed) => Console.WriteLine($"{progressed.FilesIndexed} files indexed"));

   protected override void RegisterNonTransactionalTypermediaTommandHandlers(INonTransactionalTypermediaTommandHandlerRegistrar handle) => handle
      .ForTommand((ShowDesktopTommand _) => Console.WriteLine("The desktop's window is shown"));
}

static class DesktopProcess
{
   internal static async Task RunAsync(DirectoryInfo suiteDirectory, Task applicationExit)
   {
      using var registry = InterprocessEndpointRegistry.OpenOrCreate("DesktopSuite.EndpointRegistry", suiteDirectory);
      await using var host = EndpointHost.Production.Create(() => new MicrosoftContainerBuilder(), new DesktopSuiteEnvironment(registry));
      host.RegisterEndpoint(new DesktopEndpointDeclaration());
      await host.StartAsync();

      await applicationExit;
   }
}
#endregion

static class SelfUpdatingDesktopProcess
{
   internal static async Task RunAsync(DirectoryInfo suiteDirectory, Task updateDownloaded)
   {
      using var registry = InterprocessEndpointRegistry.OpenOrCreate("DesktopSuite.EndpointRegistry", suiteDirectory);
      await using var host = EndpointHost.Production.Create(() => new MicrosoftContainerBuilder(), new DesktopSuiteEnvironment(registry));
      var desktop = host.RegisterEndpoint(new DesktopEndpointDeclaration());
      await host.StartAsync();

      await updateDownloaded;
      #region handing_over
      //The updated desktop process starts after this one has exited, and announces the desktop's endpoint within 30 seconds.
      await desktop.HandOverToSuccessorAsync(TimeSpan.FromSeconds(30));
      #endregion
   }
}

#region client_process
//A tool that makes the desktop show its window, and then exits. It hosts no endpoint.
static class ShowDesktopTool
{
   internal static async Task RunAsync(DirectoryInfo suiteDirectory)
   {
      //The client uses the registry until it is disposed. The registry is declared first, so it is disposed last.
      using var registry = InterprocessEndpointRegistry.OpenOrCreate("DesktopSuite.EndpointRegistry", suiteDirectory);
      await using var client = TypermediaClient.Build(new MicrosoftContainerBuilder(), registry, it => it
         .ConfigureTransport(registrar => registrar.NamedPipeEndpointTransportClient())
         .DeclareRequiredTypeMappings(registrar => registrar.RequireMappedTypesFromAssemblyContaining<ShowDesktopTommand>()));

      await client.Navigator.PostAsync(new ShowDesktopTommand());
   }
}
#endregion

static class DesktopStarter
{
   internal static async Task StartDesktopUnlessItRunsAsync(InterprocessEndpointRegistry registry, FileInfo desktopProgram)
   {
      #region looking_up
      if(await registry.GetAddressAsync(DesktopEndpoint.Id) is null) Process.Start(desktopProgram.FullName);
      #endregion
   }
}

static class AcrossMachinesExample
{
   internal static async Task HostRegistryServerAsync(Task applicationExit)
   {
      #region registry_server
      await using var server = EndpointRegistryServer.StartListeningAt(new IPEndPoint(IPAddress.Parse("192.168.1.10"), 7540));
      #endregion

      await applicationExit;
   }

   internal static async Task OpenRegistryAsync(Task applicationExit)
   {
      #region network_registry
      await using var registry = NetworkEndpointRegistry.Open("Shop", new DnsEndPoint("registry.example.com", 7540));
      #endregion

      await applicationExit;
   }
}

#region indexer_process
class IndexerEndpointDeclaration : BestEffortEndpointDeclaration<IndexerEndpoint>
{
   //Tevents that are published before the desktop is discovered are held for it, and not lost.
   protected override IReadOnlyList<EndpointId> RequiredPeers => [DesktopEndpoint.Id];

   protected override void RegisterComponents(IComponentRegistrar registrar) => registrar
      .RequireMappedTypesFromAssemblyContaining<IIndexingProgressed>();
}

static class IndexerProcess
{
   internal static async Task RunAsync(DirectoryInfo suiteDirectory, Task applicationExit)
   {
      using var registry = InterprocessEndpointRegistry.OpenOrCreate("DesktopSuite.EndpointRegistry", suiteDirectory);
      await using var host = EndpointHost.Production.Create(() => new MicrosoftContainerBuilder(), new DesktopSuiteEnvironment(registry));
      var indexer = host.RegisterEndpoint(new IndexerEndpointDeclaration());
      await host.StartAsync();

      var publisher = indexer.ServiceLocator.Resolve<IIndependentTeventPublisher>();
      foreach(var filesIndexed in new[] { 100, 200, 300 })
         publisher.Publish(new IndexingProgressed(filesIndexed));

      await applicationExit;
   }
}
#endregion
