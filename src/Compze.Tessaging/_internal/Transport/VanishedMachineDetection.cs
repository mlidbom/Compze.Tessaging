using System.Net.Sockets;

namespace Compze.Tessaging._internal.Transport;

static class VanishedMachineDetection
{
   internal static readonly TimeSpan ConnectionTimeout = TimeSpan.FromSeconds(5);

   const int KeepaliveIdleSeconds = 5;
   const int KeepaliveIntervalSeconds = 1;
   const int KeepaliveRetryCount = 5;

   internal static void EnableKeepalive(Socket connectedSocket)
   {
      connectedSocket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
      connectedSocket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, KeepaliveIdleSeconds);
      connectedSocket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, KeepaliveIntervalSeconds);
      connectedSocket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, KeepaliveRetryCount);
   }
}
