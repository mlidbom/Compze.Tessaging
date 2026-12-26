using System.Net;
using System.Net.Sockets;
using Compze.Internals.Contracts;
using Compze.Hosting.AcrossMachines._private;
using Compze.Internals.Logging;
using Compze.Threading.Tasks;
using Compze.Tessaging._internal.Transport.Tcp;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Threading.ResourceAccess;

namespace Compze.Hosting.AcrossMachines;

///<summary>Hosts registries through which endpoints on different machines discover each other. Each process opens<br/>
/// a registry on the server with <see cref="NetworkEndpointRegistry.Open"/>.</summary>
///<remarks>
/// <para>Registries with different names are independent of each other.</para>
/// <para>A process's addresses are listed as long as it is connected to the server. If the process ends, they are<br/>
/// removed at once. If its machine fails or loses the network, they are removed after about ten seconds.</para>
/// <para>The connections are neither authenticated nor encrypted. Use the server only on networks where that is<br/>
/// acceptable.</para>
///</remarks>
public sealed class EndpointRegistryServer : IAsyncDisposable
{
   readonly Socket _listeningSocket;
   readonly CancellationTokenSource _stopping = new();
   readonly IAwaitableThreadShared<NamedRegistries> _registries = IAwaitableThreadShared.New(new NamedRegistries());
   int _disposalStarted;

   ///<summary>Starts a server that listens at <paramref name="address"/>. With port 0, the operating system<br/>
   /// chooses a free port, which <see cref="Address"/> then contains.</summary>
   public static EndpointRegistryServer StartListeningAt(IPEndPoint address) => new(address);

   EndpointRegistryServer(IPEndPoint listenAddress)
   {
      _listeningSocket = TcpListeningSocket.StartListening(listenAddress);
      Address = (IPEndPoint)_listeningSocket.LocalEndPoint._assert().NotNull();
      Stopped = Task.Run(ServeUntilStoppedAsync).Unwrap();
   }

   ///<summary>The address that the server listens at.</summary>
   public IPEndPoint Address { get; }

   ///<summary>Completes when the server has stopped. Faults if the server stopped because it could not accept a<br/>
   /// connection, or if serving a process failed for another reason than that its connection ended.</summary>
   ///<remarks>When the server has stopped, every <see cref="NetworkEndpointRegistry"/> that was connected to it<br/>
   /// lists nothing, and keeps trying to connect to a server at the address.</remarks>
   public Task Stopped { get; }

   ///<summary>Stops the server. Throws what <see cref="Stopped"/> faulted with, also if the server had already<br/>
   /// stopped.</summary>
   public async ValueTask DisposeAsync()
   {
      if(Interlocked.Exchange(ref _disposalStarted, 1) != 0) return; //Disposed before.
      try
      {
         await _stopping.CancelAsync().caf();
         await Stopped.caf();
      }
      finally
      {
         _listeningSocket.Dispose();
         _stopping.Dispose();
      }
   }

   async Task<Task> ServeUntilStoppedAsync()
   {
      var participantTasks = new List<Task>();
      var accepting = AcceptParticipantsUntilStoppedAsync(participantTasks);
      await accepting.caf(ConfigureAwaitOptions.SuppressThrowing);

      await _stopping.CancelAsync().caf(); //Ends serving every participant, also when accepting ended on a failure rather than on disposal.
      _listeningSocket.Dispose(); //Reject new connections once the accept loop has ended.
      var serverTasks = Task.WhenAll([accepting, ..participantTasks]);
      await serverTasks.caf(ConfigureAwaitOptions.SuppressThrowing);

      if(accepting.Exception?.InnerException is {} acceptFailure) this.Log().Critical(acceptFailure, $"The registry server at {Address} failed to accept a connection, and has stopped.");
      return serverTasks;
   }

   async Task AcceptParticipantsUntilStoppedAsync(List<Task> participantTasks)
   {
      while(true)
      {
         Socket connectedSocket;
         try
         {
            connectedSocket = await TcpConnection.AcceptSkippingResetConnectionsAsync(_listeningSocket, _stopping.Token).caf();
         }
#pragma warning disable CA1031 // Once disposal has requested the stop, any exception from the accept ends the loop.
         catch(Exception) when(_stopping.IsCancellationRequested)
#pragma warning restore CA1031
         {
            return;
         }

         participantTasks.RemoveAll(task => task.IsCompletedSuccessfully);
         participantTasks.Add(ServeParticipantAsync(connectedSocket));
      }
   }

   async Task ServeParticipantAsync(Socket connectedSocket)
   {
      var participant = new RegistryParticipant(TcpConnection.CreateNetworkStream(connectedSocket), _registries);
      try
      {
         await participant.ServeConnectionAsync(_stopping.Token).caf();
      }
      finally
      {
         await participant.DisposeAsync().caf();
      }
   }
}
