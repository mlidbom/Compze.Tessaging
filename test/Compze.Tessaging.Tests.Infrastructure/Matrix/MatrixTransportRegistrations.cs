using Compze.Tests.Infrastructure.Matrix;
using System.Net;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Tessaging.Transport.NamedPipes;
using Compze.Tessaging.Transport.Tcp;
using System.Diagnostics;

namespace Compze.Tessaging.Tests.Infrastructure.Matrix;

public static class MatrixTransportRegistrations
{
   //review-naming: MatrixTransportRegistrations in the suite's matrix composition.
   extension(IComponentRegistrar @this)
   {
      public IComponentRegistrar RegisterMatrixEndpointTransport() =>
         TestEnv.Transport.RegisterEndpointTransport(@this);

      public IComponentRegistrar RegisterMatrixClientTransport() =>
         TestEnv.Transport.RegisterClientTransport(@this);
   }

   extension(MatrixTransport @this)
   {
      internal IComponentRegistrar RegisterEndpointTransport(IComponentRegistrar registrar) => @this switch
      {
         MatrixTransport.NamedPipes => registrar.NamedPipeEndpointTransport(),
         MatrixTransport.Tcp => registrar.TcpEndpointTransport(listenAddress: IPAddress.Loopback),
         _ => throw new UnreachableException($"{@this} is not a {nameof(MatrixTransport)}.")
      };

      internal IComponentRegistrar RegisterClientTransport(IComponentRegistrar registrar) => @this switch
      {
         MatrixTransport.NamedPipes => registrar.NamedPipeEndpointTransportClient(),
         MatrixTransport.Tcp => registrar.TcpEndpointTransportClient(),
         _ => throw new UnreachableException($"{@this} is not a {nameof(MatrixTransport)}.")
      };
   }
}
