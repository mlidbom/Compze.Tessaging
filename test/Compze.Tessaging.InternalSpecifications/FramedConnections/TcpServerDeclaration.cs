using System.Net;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.FramedConnections;
using Compze.Tessaging._private.Transport.Tcp;

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

///<summary>The endpoint of a <see cref="HostedTcpEndpoint{TConnection}"/>: it serves over TCP, through a<br/>
/// <see cref="ConnectionReplacingListener"/>.</summary>
sealed class TcpServerDeclaration(Func<Stream, Stream> replaceConnection, TimeProvider clock) : BestEffortEndpointDeclaration<TcpServerDeclaration>, IEndpointIdentity
{
   readonly Func<Stream, Stream> _replaceConnection = replaceConnection;
   readonly TimeProvider _clock = clock;

   public static string Name => "TcpServer";
   public static EndpointId Id { get; } = new(Guid.Parse("a96c7180-33d9-4df8-b91b-a9bcadc80983"));

   protected override void RegisterComponents(IComponentRegistrar registrar) =>
      registrar.RequireTessagingInternalSpecificationTypeMappings()
               .Register(Singleton.For<TimeProvider>().Instance(_clock))
               .Register(TransportRequestHandlerMap.RegisterWith)
               .Register(Singleton.For<IEndpointTransportServer>()
                                  .CreatedBy((TransportRequestHandlerMap handlers, ITaskRunner taskRunner) =>
                                                new FramedConnectionEndpointTransportServer(new ConnectionReplacingListener(new TcpConnectionListener(IPAddress.Loopback, taskRunner), _replaceConnection), handlers, taskRunner)));
}
