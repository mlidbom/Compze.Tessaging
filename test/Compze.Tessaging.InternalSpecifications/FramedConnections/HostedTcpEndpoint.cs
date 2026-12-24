using System.Net.Sockets;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tessaging._private.Transport.FramedConnections;
using Compze.Tessaging._private.Transport.Tcp;
using Compze.Tests.Infrastructure.Clock;
using Compze.Tests.Infrastructure.Matrix;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

///<summary>An endpoint, alone in its host, which serves over TCP the connections that a specification opens to it, the first of them<br/>
/// through a <typeparamref name="TConnection"/>. It handles only what every endpoint does, such as an endpoint discovery query.</summary>
///<remarks>Whatever transport the test's combination of pluggable components names, the endpoint serves over TCP: what the<br/>
/// specifications that use it are about is how a <see cref="NetworkStream"/> fails.</remarks>
sealed class HostedTcpEndpoint<TConnection> : IAsyncDisposable where TConnection : TcpConnectionDouble
{
   readonly TestingEndpointHost _host = MatrixEndpointHost.Create();
   readonly Func<NetworkStream, TConnection> _createFirstConnection;
   readonly TaskCompletionSource<TConnection> _firstConnection = new(TaskCreationOptions.RunContinuationsAsynchronously);

   ITypeMap _typeMap = null!;

   HostedTcpEndpoint(Func<NetworkStream, TConnection> createFirstConnection) => _createFirstConnection = createFirstConnection;

   internal static async Task<HostedTcpEndpoint<TConnection>> StartAsync(Func<NetworkStream, TConnection> createFirstConnection)
   {
      var hosted = new HostedTcpEndpoint<TConnection>(createFirstConnection);
      var endpoint = hosted._host.RegisterEndpoint(new TcpServerDeclaration(hosted.ReplaceFirstConnection, hosted.Clock));
      await hosted._host.StartAsync();
      hosted.Address = endpoint.Address!;
      hosted._typeMap = endpoint.ServiceLocator.Resolve<ITypeMap>();
      hosted.FatalFailures = endpoint.ServiceLocator.Resolve<FatalFailures>();
      return hosted;
   }

   internal EndpointAddress Address { get; private set; } = null!;

   ///<summary>The endpoint's clock.</summary>
   internal RunningFakeTimeProvider Clock { get; } = new();
   internal FatalFailures FatalFailures { get; private set; } = null!;

   ///<summary>The server's end of the first connection, once the endpoint has accepted it.</summary>
   internal Task<TConnection> FirstConnection => _firstConnection.Task;

   ///<summary>Starts opening connection <paramref name="number"/> of the client instance <paramref name="clientInstance"/>, which the caller<br/>
   /// disposes.</summary>
   internal ClientConnection Connect(Guid clientInstance, ulong number)
   {
      var connection = new ClientConnection(new TcpConnectionOpener(), Address, new ExchangeFraming.ClientIntroduction(clientInstance, number), retired: _ => {}, ConnectionLog.OfClient);
      connection.Start();
      return connection;
   }

   ///<summary>Asks the endpoint about itself over <paramref name="connection"/>. Null when the request was certainly never written.</summary>
   internal Task<TransportResponse?> QueryEndpointAsync(ClientConnection connection)
   {
      var query = new EndpointInformationQuery();
      return connection.ExchangeAsync(new TransportRequest(TransportRequestKind.EndpointDiscoveryQuery, TessageId.New(), _typeMap.GetId(query.GetType()), EndpointInformationQuerySerializer.SerializeQuery(query)), CancellationToken.None);
   }

   Stream ReplaceFirstConnection(Stream connection)
   {
      if(_firstConnection.Task.IsCompleted) return connection;
      var first = _createFirstConnection((NetworkStream)connection);
      _firstConnection.SetResult(first);
      return first;
   }

   ///<summary>Disposes the host, which waits until the endpoint has stopped serving every connection, and returns what the disposal<br/>
   /// reported: null when nothing failed.</summary>
   internal async Task<AggregateException?> DisposeHostAsync()
   {
      try
      {
         await _host.DisposeAsync();
         return null;
      }
      catch(AggregateException exception)
      {
         return exception;
      }
   }

   public async ValueTask DisposeAsync()
   {
      await DisposeHostAsync();
      Clock.Dispose();
   }
}
