using System.Net;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tessaging._private.Transport.FramedConnections;
using Compze.Tessaging._private.Transport.Tcp;
using Compze.Tessaging.Typermedia.Client;

namespace Compze.Tessaging.Transport.Tcp;

///<summary>Registers the TCP transport, which connects processes on the same machine or on different machines.</summary>
public static class TcpEndpointTransportRegistrar
{
   ///<summary>Registers the TCP transport for an endpoint. It connects processes on the same machine or on<br/>
   /// different machines.</summary>
   ///<remarks>
   /// <para>The transport neither authenticates nor encrypts. Anyone who can connect to the address can<br/>
   /// communicate with the endpoint, and anyone on the network between two endpoints can read what they send. Use<br/>
   /// it only on networks where that is acceptable.</para>
   /// <para>The endpoint listens at <paramref name="listenAddress"/> and announces it, with a port that the<br/>
   /// operating system chooses at each start. It must be an address of this machine that the other endpoints can<br/>
   /// connect to: <see cref="IPAddress.Loopback"/> if they are all on this machine, or else the machine's address<br/>
   /// on their network. <see cref="IPAddress.Any"/> is not allowed.</para>
   ///</remarks>
   public static IComponentRegistrar TcpEndpointTransport(this IComponentRegistrar registrar, IPAddress listenAddress)
   {
      TcpAddress.AssertValidListenAddress(listenAddress);

      return registrar.TcpEndpointTransportClient()
                      .RegisterEndpointInformationQueryTransportIfMissing()
                      .RegisterTcpEndpointTransportServerIfMissing(listenAddress);
   }

   extension(IComponentRegistrar @this)
   {
      ///<summary>Registers the TCP transport for a <see cref="TypermediaClient"/>. See<br/>
      /// <see cref="TypermediaClientBuilder.ConfigureTransport"/>.</summary>
      public IComponentRegistrar TcpEndpointTransportClient() =>
         @this.IsRegistered<IEndpointTransportClient>()
            ? @this
            : @this.Register(Singleton.For<IEndpointTransportClient>().CreatedBy((ConnectionLog log) => new FramedConnectionEndpointTransportClient(new TcpConnectionOpener(), log)));
   }

   extension(Endpoints.EndpointBuilder @this)
   {
      ///<summary>Configures the endpoint to use the TCP transport.</summary>
      ///<inheritdoc cref="TcpEndpointTransport(IComponentRegistrar, IPAddress)"/>
      public Endpoints.EndpointBuilder TcpEndpointTransport(IPAddress listenAddress) => @this.ConfigureTransport(registrar => registrar.TcpEndpointTransport(listenAddress));
   }
}
