using Compze.DependencyInjection.Abstractions;

using Compze.DependencyInjection;
using Compze.Tessaging._private.Transport.FramedConnections;
using Compze.Tessaging._private.Transport.NamedPipes;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;

namespace Compze.Tessaging.Transport.NamedPipes;

///<summary>Registers the named-pipe transport, which connects processes on the same machine.</summary>
public static class NamedPipeEndpointTransportRegistrar
{
   ///<summary>Registers the named-pipe transport for an endpoint. It connects processes on the same machine.</summary>
   public static IComponentRegistrar NamedPipeEndpointTransport(this IComponentRegistrar registrar)
      => registrar.NamedPipeEndpointTransportClient()
                  .RegisterEndpointInformationQueryTransportIfMissing()
                  .RegisterNamedPipeEndpointTransportServerIfMissing();

   extension(IComponentRegistrar @this)
   {
      ///<summary>Registers the named-pipe transport for a <see cref="Typermedia.Client.TypermediaClient"/>.</summary>
      public IComponentRegistrar NamedPipeEndpointTransportClient() =>
         @this.IsRegistered<IEndpointTransportClient>()
            ? @this
            : @this.Register(Singleton.For<IEndpointTransportClient>().CreatedBy((ConnectionLog log) => new FramedConnectionEndpointTransportClient(new NamedPipeConnectionOpener(), log)));
   }

   extension(Endpoints.EndpointBuilder @this)
   {
      ///<summary>Configures the endpoint to use the named-pipe transport. It connects processes on the same<br/>
      /// machine.</summary>
      public Endpoints.EndpointBuilder NamedPipeEndpointTransport() => @this.ConfigureTransport(registrar => registrar.NamedPipeEndpointTransport());
   }
}
