using System.Net.Sockets;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging._internal.Transport;

static class ConnectionErrors
{
   const int BrokenPipeHResult = unchecked((int)0x8007006D);

   const int NoDataHResult = unchecked((int)0x800700E8);

   internal static bool IsDisconnect(IOException failure) =>
      failure is ServerClosedConnectionException
      || failure is EndOfStreamException //The client closed its end, so the read found no more bytes. Observed on Windows.
      || failure.HResult is BrokenPipeHResult or NoDataHResult
      || failure.InnerException is SocketException socket && IsClientDisconnect(socket.SocketErrorCode);

   static bool IsClientDisconnect(SocketError error) => error is
      SocketError.ConnectionReset     //The client's process ended, or the client reset the connection. Observed on Windows.
      or SocketError.ConnectionAborted //The operating system of the client or of this machine dropped the connection. Documented.
      or SocketError.TimedOut         //Keepalive got no response: the client's machine, or the network to it, disappeared. Documented.
      or SocketError.NetworkReset     //Keepalive on Windows dropped the connection. Documented.
      or SocketError.Shutdown         //EPIPE on Linux: the client has closed its socket or named pipe. Documented.
      or SocketError.HostUnreachable  //Linux: nothing responds at the client's address on the server's own network, or a router or a firewall reports that the client is unreachable. Found in Linux's source.
      or SocketError.NetworkUnreachable //Linux: a router has no route to the client's network. Found in Linux's source.
      or SocketError.HostDown         //Linux: a router doesn't know the client's machine. Found in Linux's source.
      or SocketError.ConnectionRefused; //Linux: a firewall between the machines rejects the packets as if the client's port were closed. Found in Linux's source.
}
