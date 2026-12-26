using System.Net;
using System.Net.Sockets;
using Compze.Internals.Contracts;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._internal.Transport.Tcp;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.Transport.FramedConnections;

namespace Compze.Tessaging._private.Transport.Tcp;

sealed class TcpConnectionListener : IConnectionListener
{
   readonly IPAddress _listenAddress;
   readonly ITaskRunner _taskRunner;
   readonly CancellationTokenSource _cancellationSource = new();
   Socket? _listeningSocket;
   EndpointAddress? _address;
   Task? _acceptLoop;

   internal TcpConnectionListener(IPAddress listenAddress, ITaskRunner taskRunner)
   {
      _listenAddress = listenAddress;
      _taskRunner = taskRunner;
   }

   public EndpointAddress Address => _address._assert().NotNull();

   public void StartListening(Action<Stream> serveConnection)
   {
      State.Assert(_listeningSocket is null);
      //Port 0 requests a free port, so every server start listens at a fresh address.
      _listeningSocket = TcpListeningSocket.StartListening(new IPEndPoint(_listenAddress, port: 0));
      _address = TcpAddress.CreateServerAddress((IPEndPoint)_listeningSocket.LocalEndPoint._assert().NotNull());
      _acceptLoop = _taskRunner.RunAsync($"Accepting connections at {_address.Uri}", () => AcceptLoopAsync(serveConnection));
   }

   public async Task StopListeningAsync()
   {
      if(_acceptLoop is not {} acceptLoop) return;
      _acceptLoop = null;
      await _cancellationSource.CancelAsync().caf();
      //Closing the socket also interrupts an accept that the token hasn't cancelled yet, so the loop ends because of the
      //cancellation in either case.
      ListeningSocket.Dispose();
      await acceptLoop.caf();
   }

   public async ValueTask DisposeAsync()
   {
      await StopListeningAsync().caf();
      //Also closes a listening socket whose accept loop never started, because StartListening failed after the socket listened.
      _listeningSocket?.Dispose();
      _cancellationSource.Dispose();
   }

   Socket ListeningSocket => _listeningSocket._assert().NotNull();

   async Task AcceptLoopAsync(Action<Stream> serveConnection)
   {
      while(!_cancellationSource.IsCancellationRequested)
      {
         var connection = await AcceptUntilStoppedAsync().caf();
         if(connection is null) return;
         serveConnection(connection);
      }
   }

   async Task<Stream?> AcceptUntilStoppedAsync()
   {
      Socket connectedSocket;
      try
      {
         connectedSocket = await TcpConnection.AcceptSkippingResetConnectionsAsync(ListeningSocket, _cancellationSource.Token).caf();
      }
#pragma warning disable CA1031 //The filter limits this to when the listener is stopping. The cancelled accept or the closed listening socket is then how the stop ends the loop, and not a failure.
      catch(Exception) when(_cancellationSource.IsCancellationRequested)
#pragma warning restore CA1031
      {
         return null;
      }

      return TcpConnection.CreateNetworkStream(connectedSocket);
   }
}
