using System.Net;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Hosting.Testing._private;
using Compze.Tessaging._internal.Transport;

namespace Compze.Tessaging.Hosting.Testing;

///<summary>Listens as an endpoint does, but makes every connection to it fail. Use it to test how a client handles<br/>
/// failed connections.</summary>
///<remarks>Disposing it throws the unexpected failures that have occurred, such as an exception from<br/>
/// <c>onClientConnected</c>.</remarks>
public interface IConnectionFailingEndpoint : IAsyncDisposable
{
   ///<summary>The address that it listens at.</summary>
   EndpointAddress Address { get; }

   ///<summary>Starts listening with the named-pipe transport.</summary>
   ///<param name="failure">How each connection fails.</param>
   ///<param name="onClientConnected">Called when a client has connected, before the connection fails. Calls for<br/>
   /// different connections can run at the same time.</param>
   static IConnectionFailingEndpoint StartListeningOnNamedPipe(ConnectionFailure failure, Action? onClientConnected = null)
   {
      return new ConnectionFailingEndpoint(StandaloneConnectionListener.CreateNamedPipeListener(), failure, onClientConnected);
   }

   ///<summary>Starts listening with the TCP transport, at a port that the operating system chooses.</summary>
   ///<param name="listenAddress">An address of this machine that the client can connect to, such as<br/>
   /// <see cref="IPAddress.Loopback"/>. <see cref="IPAddress.Any"/> is not allowed.</param>
   ///<param name="failure">How each connection fails.</param>
   ///<param name="onClientConnected">Called when a client has connected, before the connection fails. Calls for<br/>
   /// different connections can run at the same time.</param>
   static IConnectionFailingEndpoint StartListeningOnTcp(IPAddress listenAddress, ConnectionFailure failure, Action? onClientConnected = null)
   {
      return new ConnectionFailingEndpoint(StandaloneConnectionListener.CreateTcpListener(listenAddress), failure, onClientConnected);
   }
}
