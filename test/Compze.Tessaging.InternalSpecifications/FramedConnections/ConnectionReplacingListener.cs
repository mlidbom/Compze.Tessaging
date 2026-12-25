using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._private.Transport.FramedConnections;
using Compze.Tessaging._private.Transport.Tcp;

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

sealed class ConnectionReplacingListener : IConnectionListener
{
   readonly TcpConnectionListener _tcpListener;
   readonly Func<Stream, Stream> _replaceConnection;

   internal ConnectionReplacingListener(TcpConnectionListener tcpListener, Func<Stream, Stream> replaceConnection)
   {
      _tcpListener = tcpListener;
      _replaceConnection = replaceConnection;
   }

   public EndpointAddress Address => _tcpListener.Address;
   public void StartListening(Action<Stream> serveConnection) => _tcpListener.StartListening(connection => serveConnection(_replaceConnection(connection)));
   public Task StopListeningAsync() => _tcpListener.StopListeningAsync();
   public ValueTask DisposeAsync() => _tcpListener.DisposeAsync();
}
