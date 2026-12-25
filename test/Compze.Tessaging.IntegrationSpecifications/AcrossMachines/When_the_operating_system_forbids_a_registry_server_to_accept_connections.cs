using System.Net;
using System.Net.Sockets;
using Compze.Hosting.AcrossMachines;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.FileSystem;
using Compze.Tessaging.IntegrationSpecifications.SameMachine;
using Compze.xUnitBDD;
using static Compze.Must.MustActions;

// ReSharper disable InconsistentNaming for testing
#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.AcrossMachines;

public class When_the_operating_system_forbids_a_registry_server_to_accept_connections : UniversalTestBase
{
   const string LinuxOnlyReason = "Only Linux lets a process forbid itself to accept connections.";
   static readonly TimeSpan ConnectionTimeout = TimeSpan.FromSeconds(30);

   readonly DirectoryInfo _workDirectory = TestProcessDirectory.GetOrCreateSubdirectory("registry-server-forbidden-to-accept").CreateSubdirectory(Guid.NewGuid().ToString("N"));
   readonly EndpointAddress _announcedAddress = new(new Uri("compze.tcp://192.0.2.1:1001/"));
   EndpointHostProcessHandle? _serverProcess;
   NetworkEndpointRegistry? _previouslyOpenedRegistry;
   Socket? _client;
   IPEndPoint _serverAddress = null!;
   string _serverFailureType = null!;

   public static bool IsLinux => OperatingSystem.IsLinux();

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      if(!IsLinux) return;

      _serverProcess = EndpointHostProcessHandle.StartRegistryServer(_workDirectory, enableAcceptRestriction: true);
      _serverAddress = _serverProcess.AwaitRegistryServerAddress();
      _previouslyOpenedRegistry = NetworkEndpointRegistry.Open("the registry opened before", _serverAddress);
      _previouslyOpenedRegistry.AnnounceEndpointAddress(new EndpointId(Guid.NewGuid()), _announcedAddress);
      _previouslyOpenedRegistry.AwaitListedAddresses(_announcedAddress); //By now the server serves the registry.

      using var connectionCancellation = new CancellationTokenSource(ConnectionTimeout);
      await _serverProcess.DisableRegistryServerAcceptAsync(connectionCancellation.Token);
      await ConnectClientAsync(connectionCancellation.Token);
      _serverFailureType = await _serverProcess.AwaitRegistryServerFailureTypeAsync(connectionCancellation.Token);
   }

   async Task ConnectClientAsync(CancellationToken cancellationToken)
   {
      _client = new Socket(_serverAddress.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
      try { await _client.ConnectAsync(_serverAddress, cancellationToken); }
      catch(SocketException reset) when(reset.SocketErrorCode == SocketError.ConnectionReset) {}
   }

   protected override async Task DisposeAsyncInternal()
   {
      _client?.Dispose();
      if(_previouslyOpenedRegistry != null) await _previouslyOpenedRegistry.DisposeAsync();
      if(_serverProcess != null) await _serverProcess.DisposeAsync();
      _workDirectory.Delete(recursive: true);
      await base.DisposeAsyncInternal();
   }

   [XF(Skip = LinuxOnlyReason, SkipUnless = nameof(IsLinux))]
   public void the_servers_Stopped_task_fails_with_the_SocketException_accepting_failed_with() =>
      _serverFailureType.Must().Be(typeof(SocketException).FullName);

   [XF(Skip = LinuxOnlyReason, SkipUnless = nameof(IsLinux))]
   public void the_registry_opened_before_lists_no_address() => _previouslyOpenedRegistry!.AwaitListedAddresses().Must().BeEmpty();

   [XF(Skip = LinuxOnlyReason, SkipUnless = nameof(IsLinux))]
   public async Task the_server_refuses_connections()
   {
      using var anotherClient = new Socket(_serverAddress.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
      (await InvokingAsync(async () => await anotherClient.ConnectAsync(_serverAddress)).Must().ThrowAsync<SocketException>())
        .Which.SocketErrorCode.Must().Be(SocketError.ConnectionRefused);
   }
}
