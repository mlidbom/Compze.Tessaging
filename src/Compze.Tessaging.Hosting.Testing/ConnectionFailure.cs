using Compze.Tessaging.Hosting.Testing._private;

namespace Compze.Tessaging.Hosting.Testing;

///<summary>How the connections to an <see cref="IConnectionFailingEndpoint"/> fail.</summary>
public abstract class ConnectionFailure
{
   private protected ConnectionFailure() {}

   ///<summary>Closes each connection as soon as the client has opened it, before the client can send anything. The<br/>
   /// client then knows that its call was not executed.</summary>
   public static ConnectionFailure ImmediateDisconnect { get; } = new ImmediateDisconnectFailure();

   internal abstract Task FailAsync(Stream connection, CancellationToken endpointStopping);
}
