using Compze.Tests.Infrastructure.Matrix;
using System.Net;
using Compze.Internals.Testing;
using Compze.Tessaging.Hosting.Testing;

namespace Compze.Tessaging.Tests.Infrastructure.Matrix;

public static class MatrixConnectionFailingEndpoint
{
   public static IConnectionFailingEndpoint StartListening(ConnectionFailure failure, Action? onClientConnected = null) => TestEnv.Transport switch
   {
      MatrixTransport.NamedPipes => IConnectionFailingEndpoint.StartListeningOnNamedPipe(failure, onClientConnected),
      MatrixTransport.Tcp        => IConnectionFailingEndpoint.StartListeningOnTcp(IPAddress.Loopback, failure, onClientConnected),
      _                    => throw new NotSupportedException($"No endpoint that fails its connections listens on {TestEnv.Transport}.")
   };
}
