using System.Net;
using System.Net.Sockets;
using Compze.Internals.Logging;
using Compze.Threading.Tasks;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Tcp;

namespace Compze.Tessaging._internal.Transport.Tcp;

static class TcpConnection
{
   internal static Socket Connect(EndPoint serverAddress, TimeSpan timeout, CancellationToken cancellationToken)
   {
      using var timeoutOrCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      using var timer = DedicatedThreadTimer.Schedule(timeout, timeoutOrCancellation.Cancel);
      try
      {
         timeoutOrCancellation.Token.ThrowIfCancellationRequested();
         if(serverAddress is DnsEndPoint host) return TcpHostConnector.Connect(host, timeoutOrCancellation.Token);
         return ConnectToAddress(serverAddress, timeoutOrCancellation.Token);
      }
      catch(Exception exception) when(exception is SocketException or ObjectDisposedException or OperationCanceledException && timeoutOrCancellation.IsCancellationRequested)
      {
         cancellationToken.ThrowIfCancellationRequested();
         throw new TimeoutException($"There was no response to the attempt to connect to {serverAddress} within {timeout.TotalSeconds:0.#} seconds.", exception);
      }
   }

   static Socket ConnectToAddress(EndPoint address, CancellationToken cancellationToken)
   {
      var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
      try
      {
         using(cancellationToken.Register(socket.Dispose)) socket.Connect(address);
         cancellationToken.ThrowIfCancellationRequested(); //Cancellation may have closed the socket just as it connected.
         return socket;
      }
      catch
      {
         socket.Dispose();
         throw;
      }
   }

   internal static async Task<Socket> AcceptSkippingResetConnectionsAsync(Socket listeningSocket, CancellationToken cancellationToken)
   {
      while(true)
      {
         try
         {
            return await listeningSocket.AcceptAsync(cancellationToken).caf();
         }
         catch(SocketException exception) when(exception.SocketErrorCode == SocketError.ConnectionReset)
         {
            CompzeLogger.For(typeof(TcpConnection)).Warning(exception, $"A client reset its connection to {listeningSocket.LocalEndPoint} before the connection was accepted. Accepting the next one.");
         }
      }
   }

   internal static Stream CreateNetworkStream(Socket connectedSocket)
   {
      try
      {
         connectedSocket.NoDelay = true;
         VanishedMachineDetection.EnableKeepalive(connectedSocket);
         return new NetworkStream(connectedSocket, ownsSocket: true);
      }
      catch //This only releases the socket and rethrows. No stream owns the socket yet, so nothing else would close it.
      {
         connectedSocket.Dispose();
         throw;
      }
   }
}
