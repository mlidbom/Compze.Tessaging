using System.Net;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.Transport.FramedConnections;
using Compze.Tessaging._private.Transport.NamedPipes;
using Compze.Tessaging._private.Transport.Tcp;

namespace Compze.Tessaging._internal.Transport;

sealed class StandaloneConnectionListener : IAsyncDisposable
{
   readonly FatalFailures _fatalAcceptFailures = new();
   readonly TaskRunnerRegistrar.TaskRunnerCore _taskRunner;
   readonly IConnectionListener _listener;

   StandaloneConnectionListener(Func<ITaskRunner, IConnectionListener> createListener)
   {
      _taskRunner = new TaskRunnerRegistrar.TaskRunnerCore(_fatalAcceptFailures);
      _listener = createListener(_taskRunner);
   }

   internal static StandaloneConnectionListener CreateNamedPipeListener() => new(taskRunner => new NamedPipeConnectionListener(taskRunner));

   internal static StandaloneConnectionListener CreateTcpListener(IPAddress listenAddress)
   {
      TcpAddress.AssertValidListenAddress(listenAddress);
      return new StandaloneConnectionListener(taskRunner => new TcpConnectionListener(listenAddress, taskRunner));
   }

   internal EndpointAddress Address => _listener.Address;

   internal void StartListening(Action<Stream> serveConnection) => _listener.StartListening(serveConnection);

   internal IReadOnlyList<Exception> FatalAcceptFailures => _fatalAcceptFailures.Reported;

   public async ValueTask DisposeAsync()
   {
      await _listener.DisposeAsync().caf();
      _taskRunner.Dispose();
   }
}
