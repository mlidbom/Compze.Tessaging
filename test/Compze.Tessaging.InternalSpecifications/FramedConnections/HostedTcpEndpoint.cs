using System.Net.Sockets;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tests.Infrastructure.Matrix;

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

   HostedTcpEndpoint(Func<NetworkStream, TConnection> createFirstConnection) => _createFirstConnection = createFirstConnection;

   internal static async Task<HostedTcpEndpoint<TConnection>> StartAsync(Func<NetworkStream, TConnection> createFirstConnection)
   {
      var hosted = new HostedTcpEndpoint<TConnection>(createFirstConnection);
      var endpoint = hosted._host.RegisterEndpoint(new TcpServerDeclaration(hosted.ReplaceFirstConnection));
      await hosted._host.StartAsync();
      hosted.Address = endpoint.Address!;
      hosted.ServiceLocator = endpoint.ServiceLocator;
      hosted.FatalFailures = endpoint.ServiceLocator.Resolve<FatalFailures>();
      return hosted;
   }

   internal EndpointAddress Address { get; private set; } = null!;
   internal IRootResolver ServiceLocator { get; private set; } = null!;
   internal FatalFailures FatalFailures { get; private set; } = null!;

   ///<summary>The server's end of the first connection, once the endpoint has accepted it.</summary>
   internal Task<TConnection> FirstConnection => _firstConnection.Task;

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

   public async ValueTask DisposeAsync() => await DisposeHostAsync();
}
