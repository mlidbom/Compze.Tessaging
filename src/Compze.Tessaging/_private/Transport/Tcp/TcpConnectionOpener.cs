using System.Net.Sockets;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._internal.Transport;
using Compze.Tessaging._internal.Transport.Tcp;
using Compze.Tessaging._private.Transport.FramedConnections;

namespace Compze.Tessaging._private.Transport.Tcp;

sealed class TcpConnectionOpener : IConnectionOpener
{
   public Stream OpenConnection(EndpointAddress address, CancellationToken cancellationToken)
   {
      try
      {
#pragma warning disable CA2000 // The stream that TcpConnection.CreateNetworkStream returns owns the socket, and closes it when it is disposed. If CreateNetworkStream fails, it closes the socket itself. The analyzer can't follow this ownership.
         return TcpConnection.CreateNetworkStream(ConnectSocket(address, cancellationToken));
#pragma warning restore CA2000
      }
      catch(SocketException failure) //Not a NoServerAtAddressException: a process may listen there, so ClientConnection.CanReconnect allows one more connection.
      {
         throw new IOException($"Could not connect to {address}: {failure.Message}", failure);
      }
   }

   static Socket ConnectSocket(EndpointAddress address, CancellationToken cancellationToken)
   {
      try
      {
         return TcpConnection.Connect(TcpAddress.GetEndPoint(address), VanishedMachineDetection.ConnectionTimeout, cancellationToken);
      }
      catch(SocketException exception) when(exception.SocketErrorCode == SocketError.ConnectionRefused)
      {
         throw new NoServerAtAddressException($"Nothing listens at {address}: the connection was refused.", exception);
      }
      catch(TimeoutException timeout)
      {
         throw new NoServerAtAddressException($"Nothing responded at {address} within {VanishedMachineDetection.ConnectionTimeout.TotalSeconds:0} seconds.", timeout);
      }
   }
}
