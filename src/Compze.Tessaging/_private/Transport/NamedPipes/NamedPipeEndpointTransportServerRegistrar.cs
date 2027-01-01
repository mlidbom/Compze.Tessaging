using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.Transport.FramedConnections;
using Compze.Tessaging.Endpoints._private;

namespace Compze.Tessaging._private.Transport.NamedPipes;

static class NamedPipeEndpointTransportServerRegistrar
{
   public static IComponentRegistrar RegisterNamedPipeEndpointTransportServerIfMissing(this IComponentRegistrar registrar) =>
      registrar.IsRegistered<IEndpointTransportServer>()
         ? registrar
         : registrar.Register(TransportRequestHandlerMap.RegisterWith)
                    .Register(
                       Singleton.For<IEndpointTransportServer>()
                                .CreatedBy((EndpointInstance instance, TransportRequestHandlerMap handlerMap, ITaskRunner taskRunner) => new FramedConnectionEndpointTransportServer(instance, new NamedPipeConnectionListener(taskRunner), handlerMap, taskRunner)));
}
