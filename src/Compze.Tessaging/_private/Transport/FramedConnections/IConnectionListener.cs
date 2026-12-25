using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._private.SystemBX.ThreadingBX;

namespace Compze.Tessaging._private.Transport.FramedConnections;

interface IConnectionListener : IAsyncDisposable
{
   EndpointAddress Address { get; }

   void StartListening(Action<Stream> serveConnection);

   Task StopListeningAsync();
}
