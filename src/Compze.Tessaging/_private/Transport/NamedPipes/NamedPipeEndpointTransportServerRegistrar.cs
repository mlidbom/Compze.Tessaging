using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.Transport.FramedConnections;

namespace Compze.Tessaging._private.Transport.NamedPipes;

static class NamedPipeEndpointTransportServerRegistrar
{
   public static IComponentRegistrar RegisterNamedPipeEndpointTransportServerIfMissing(this IComponentRegistrar registrar) =>
      registrar.IsRegistered<IEndpointTransportServer>()
         ? registrar
         : registrar.Register(TransportRequestHandlerMap.RegisterWith)
                    .Register(
                       Singleton.For<IEndpointTransportServer>()
                                .CreatedBy((TransportRequestHandlerMap handlerMap, ITaskRunner taskRunner) => new FramedConnectionEndpointTransportServer(new NamedPipeConnectionListener(taskRunner), handlerMap, taskRunner)));
}
