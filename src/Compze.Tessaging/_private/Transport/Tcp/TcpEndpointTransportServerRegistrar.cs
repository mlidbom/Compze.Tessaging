using System.Net;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.Transport.FramedConnections;
using Compze.Tessaging.Endpoints._private;

namespace Compze.Tessaging._private.Transport.Tcp;

static class TcpEndpointTransportServerRegistrar
{
   public static IComponentRegistrar RegisterTcpEndpointTransportServerIfMissing(this IComponentRegistrar registrar, IPAddress listenAddress) =>
      registrar.IsRegistered<IEndpointTransportServer>()
         ? registrar
         : registrar.Register(TransportRequestHandlerMap.RegisterWith)
                    .Register(
                       Singleton.For<IEndpointTransportServer>()
                                .CreatedBy((EndpointInstance instance, TransportRequestHandlerMap handlerMap, ITaskRunner taskRunner) => new FramedConnectionEndpointTransportServer(instance, new TcpConnectionListener(listenAddress, taskRunner), handlerMap, taskRunner)));
}
