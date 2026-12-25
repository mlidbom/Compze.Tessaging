using System.Net.Sockets;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging._internal.Transport;

static class ConnectionErrors
{
   const int BrokenPipeHResult = unchecked((int)0x8007006D);

   const int NoDataHResult = unchecked((int)0x800700E8);

   internal static bool IsDisconnect(IOException failure) =>
      failure is ServerClosedConnectionException
      || failure is EndOfStreamException //The client closed its end: the read found no more bytes. Seen.
      || failure.HResult is BrokenPipeHResult or NoDataHResult
      || failure.InnerException is SocketException socket && IsClientDisconnect(socket.SocketErrorCode);

   static bool IsClientDisconnect(SocketError error) => error is
      SocketError.ConnectionReset     //The client's process ended, or reset the connection. Seen.
      or SocketError.ConnectionAborted //The client's operating system, or this one, gave the connection up. Documented.
      or SocketError.TimedOut         //Keepalive received no response: the client's machine or the network to it vanished. Documented.
      or SocketError.NetworkReset     //Windows' keepalive gave the connection up. Documented.
      or SocketError.Shutdown         //EPIPE on Linux: the client is gone, over a socket or a named pipe. Documented.
      or SocketError.HostUnreachable  //Linux: nothing responds at the client's address on the server's own network, or a router or a firewall says that the client can't be reached. From its source.
      or SocketError.NetworkUnreachable //Linux: a router has no way to the client's network. From its source.
      or SocketError.HostDown         //Linux: a router doesn't know the client's machine. From its source.
      or SocketError.ConnectionRefused; //Linux: a firewall on the way rejects the packets as if the client's port were closed. From its source.
}
