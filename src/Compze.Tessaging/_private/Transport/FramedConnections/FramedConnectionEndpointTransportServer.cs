using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._private.SystemBX.ThreadingBX;

namespace Compze.Tessaging._private.Transport.FramedConnections;

class FramedConnectionEndpointTransportServer : IEndpointTransportServer, IAsyncDisposable
{
   readonly FramedConnectionServer _server;
   volatile EndpointAddress? _address;

   internal FramedConnectionEndpointTransportServer(EndpointInstance instance, IConnectionListener listener, TransportRequestHandlerMap handlerMap, ITaskRunner taskRunner) =>
      _server = new FramedConnectionServer(instance, listener, handlerMap, taskRunner);

   public EndpointAddress? Address => _address;

   public async Task StartAsync()
   {
      await _server.StartAsync().caf();
      _address = _server.Address;
   }

   public async Task StopAsync()
   {
      _address = null;
      await _server.StopAsync().caf();
   }

   public async ValueTask DisposeAsync() => await _server.DisposeAsync().caf();
}
