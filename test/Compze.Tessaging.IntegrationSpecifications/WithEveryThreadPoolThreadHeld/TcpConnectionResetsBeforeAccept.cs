using System.Net;
using System.Net.Sockets;

namespace Compze.Tessaging.IntegrationSpecifications.WithEveryThreadPoolThreadHeld;

static class TcpConnectionResetsBeforeAccept
{
   internal static void ResetPendingConnections(IPEndPoint server)
   {
      for(var connection = 0; connection < 3; connection++) ConnectAndReset(server);
   }

   static void ConnectAndReset(IPEndPoint server)
   {
      using var socket = new Socket(server.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
      socket.LingerState = new LingerOption(enable: true, seconds: 0); //Closing the socket then resets the connection.
      socket.Connect(server);
   }
}
