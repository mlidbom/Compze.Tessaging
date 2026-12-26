using System.Net;
using System.Net.Sockets;

namespace Compze.Tests.Infrastructure.Net;

public static class EphemeralPortTcpListener
{
   public static TcpListener StartOnLoopback()
   {
      try
      {
         return StartNewListener();
      }
      catch(SocketException bindFailure) when(bindFailure.SocketErrorCode == SocketError.NoBufferSpaceAvailable)
      {
         //hack: Windows' port tracker fails a bind to port 0 whose random pick is 65535 with WSAENOBUFS. See
         //   windows-port-tracker-fails-a-random-port in dev_docs/hacks-and-fragile-ways.md.
         return StartNewListener();
      }

      static TcpListener StartNewListener()
      {
         var listener = new TcpListener(IPAddress.Loopback, port: 0);
         try
         {
            listener.Start();
            return listener;
         }
         catch //This only releases the socket and rethrows. A listener that failed to bind still holds its socket, and no caller has received the listener.
         {
            listener.Dispose();
            throw;
         }
      }
   }
}
