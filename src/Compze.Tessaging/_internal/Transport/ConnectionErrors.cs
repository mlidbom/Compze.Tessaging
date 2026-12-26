using System.Net.Sockets;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging._internal.Transport;

static class ConnectionErrors
{
   const int BrokenPipeHResult = unchecked((int)0x8007006D);

   const int NoDataHResult = unchecked((int)0x800700E8);

   internal static bool IsDisconnect(IOException failure) =>
      failure is ServerClosedConnectionException
      || failure is EndOfStreamException //The client closed its end, so the read found no more bytes (observed on Windows).
      || failure.HResult is BrokenPipeHResult or NoDataHResult
      || failure.InnerException is SocketException socket && IsClientDisconnect(socket.SocketErrorCode);

   static bool IsClientDisconnect(SocketError error) => error is
      SocketError.ConnectionReset     //The client's process ended, or the client reset the connection (observed on Windows).
      or SocketError.ConnectionAborted //The operating system of the client or of this machine dropped the connection (documented).
      or SocketError.TimedOut         //Keepalive got no response: the client's machine, or the network to it, disappeared (documented).
      or SocketError.NetworkReset     //Keepalive on Windows dropped the connection (documented).
      or SocketError.Shutdown         //EPIPE on Linux: the client has closed its socket or named pipe (documented).
      or SocketError.HostUnreachable  //Linux: nothing responds at the client's address on the server's own network, or a router or a firewall reports that the client is unreachable (found in the Linux source code).
      or SocketError.NetworkUnreachable //Linux: a router has no route to the client's network (found in the Linux source code).
      or SocketError.HostDown         //Linux: a router reports that the client's machine is unknown (found in the Linux source code).
      or SocketError.ConnectionRefused; //Linux: a firewall between the machines rejects the packets as if the client's port were closed (found in the Linux source code).
}
