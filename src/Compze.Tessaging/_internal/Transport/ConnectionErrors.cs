using System.Net.Sockets;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging._internal.Transport;

///<summary>Identifies I/O failures caused by disconnects. The server may close a superseded connection<br/>
/// (<see cref="ServerClosedConnectionException"/>), or the client may close the connection or lose connectivity.<br/>
/// Other <see cref="IOException"/> instances indicate unexpected server failures.</summary>
///<remarks>Each code of the client's end is one that a run of the specifications showed on Windows, or one the operating system<br/>
/// documents for a connection that is dead, which no bug of the server's can cause. The named-pipe transport on Linux fails the<br/>
/// way a socket does: .NET throws an <see cref="IOException"/> wrapping the <see cref="SocketException"/>.</remarks>
///<remarks>Linux gives a connection up when the other end stops responding, and reports <see cref="SocketError.TimedOut"/> only if nothing<br/>
/// told it why. If an ICMP message did, it reports the last such error instead: <c>tcp_v4_err</c>, in its net/ipv4/tcp_ipv4.c, records it,<br/>
/// and <c>tcp_write_err</c>, in net/ipv4/tcp_timer.c, reports it. The errors are those of <c>icmp_err_convert</c>, in net/ipv4/icmp.c, and<br/>
/// <c>tab_unreach</c>, in net/ipv6/icmp.c. Listed here are those that say that the client's machine or the way to it is gone. Not<br/>
/// <see cref="SocketError.AccessDenied"/>, which a firewall that rejects packets gives over IPv6: the system also reports that when it denies<br/>
/// the server itself a read or a write.</remarks>
static class ConnectionErrors
{
   ///<summary>ERROR_BROKEN_PIPE (109): the pipe's client is gone. Seen reading and writing.</summary>
   const int BrokenPipeHResult = unchecked((int)0x8007006D);

   ///<summary>ERROR_NO_DATA (232), "The pipe is being closed": the pipe's client closed its end. Seen writing.</summary>
   const int NoDataHResult = unchecked((int)0x800700E8);

   ///<summary>Whether <paramref name="failure"/> is one with which a read or a write fails because the connection ended.</summary>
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
