using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._internal.Transport;
using Compze.Threading.ResourceAccess;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.Hosting.Testing._private;

sealed class ConnectionFailingEndpoint : IConnectionFailingEndpoint
{
   readonly StandaloneConnectionListener _listener;
   readonly ConnectionFailure _failure;
   readonly Action? _onClientConnected;
   readonly CancellationTokenSource _stopping = new();
   readonly IThreadShared<List<Task>> _connectionFailureTasks = IThreadShared.New(new List<Task>());
   bool _disposed;

   internal ConnectionFailingEndpoint(StandaloneConnectionListener listener, ConnectionFailure failure, Action? onClientConnected)
   {
      _listener = listener;
      _failure = failure;
      _onClientConnected = onClientConnected;
      _listener.StartListening(ScheduleConnectionFailure);
   }

   public EndpointAddress Address => _listener.Address;

   void ScheduleConnectionFailure(Stream connection) => _connectionFailureTasks.Locked(it => it.Add(Task.Run(() => FailAsync(connection))));

   async Task FailAsync(Stream connection)
   {
      try
      {
         _onClientConnected?.Invoke();
         await _failure.FailAsync(connection, _stopping.Token).caf();
      }
      finally { await connection.DisposeAsync().caf(); }
   }

   public async ValueTask DisposeAsync()
   {
      if(_disposed) return;
      _disposed = true;
      await _listener.DisposeAsync().caf();
      await _stopping.CancelAsync().caf();
      var connectionFailureTasks = _connectionFailureTasks.Locked(it => it.ToArray());
      await Task.WhenAll(connectionFailureTasks).caf(ConfigureAwaitOptions.SuppressThrowing);
      _stopping.Dispose();

      List<Exception> failures = [.._listener.FatalAcceptFailures, ..connectionFailureTasks.SelectMany(it => it.Exception?.InnerExceptions ?? [])];
      if(failures.Count != 0) throw new AggregateException($"The test endpoint at {Address.Uri}, which deliberately fails all connections, failed in an unexpected way.", failures);
   }
}
