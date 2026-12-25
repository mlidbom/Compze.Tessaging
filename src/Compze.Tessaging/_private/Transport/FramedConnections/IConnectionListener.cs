using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Transport.FramedConnections;

interface IConnectionListener : IAsyncDisposable
{
   EndpointAddress Address { get; }

   void StartListening(Action<Stream> serveConnection);

   Task StopListeningAsync();
}
