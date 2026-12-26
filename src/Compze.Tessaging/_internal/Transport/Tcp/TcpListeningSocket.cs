using System.Net;
using System.Net.Sockets;
using Compze.Internals.Logging;

namespace Compze.Tessaging._internal.Transport.Tcp;

static class TcpListeningSocket
{
   internal static Socket StartListening(IPEndPoint listenAddress)
   {
      var socket = BindWithPortTrackerRetry(listenAddress);
      try
      {
         socket.Listen();
         return socket;
      }
      catch //This only releases the socket and rethrows. No caller has received the socket, so nothing else would close it.
      {
         socket.Dispose();
         throw;
      }
   }

   static Socket BindWithPortTrackerRetry(IPEndPoint address)
   {
      try
      {
         return CreateBoundSocket(address);
      }
      catch(SocketException bindFailure) when(IsPossibleWindowsPortTrackerFailure(bindFailure))
      {
         //hack: Windows' port tracker (fse.sys, on with Hyper-V) fails a bind to port 0 whose random pick is 65535, which wraps
         //   to 0, with WSAENOBUFS. See windows-port-tracker-fails-a-random-port in dev_docs/hacks-and-fragile-ways.md, and
         //   topic 11e2ab9ec1e248e89d998b015f8566a4.
         CompzeLogger.For(typeof(TcpListeningSocket)).Info($"Binding a socket to a free port of {address.Address} failed with WSAENOBUFS. A defect in Windows' port tracker causes about 1 in 16,000 such binds to fail. Retrying once.");
         return CreateBoundSocket(address);
      }

      bool IsPossibleWindowsPortTrackerFailure(SocketException bindFailure) =>
         address.Port == 0 && bindFailure.SocketErrorCode == SocketError.NoBufferSpaceAvailable;
   }

   static Socket CreateBoundSocket(IPEndPoint address)
   {
      var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
      try
      {
         socket.Bind(address);
         return socket;
      }
      catch //This only releases the socket and rethrows. No caller has received the socket, so nothing else would close it.
      {
         socket.Dispose();
         throw;
      }
   }
}
