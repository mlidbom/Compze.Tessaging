using Compze.Threading.Tasks;
using Compze.Threading;

namespace Compze.Tessaging._private.Transport.FramedConnections;

sealed class ServerPeer : IClientInstancePresence, IDisposable
{
   readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
   public Task Ended => _ended.Task;

   public void Dispose()
   {
      Reader.Dispose();
      _ended.TrySetResult();
   }

   internal int Connections { get; set; }

   internal SemaphoreSlim Reader { get; } = new(1, 1);
   readonly IAwaitableMonitor _state = IAwaitableMonitor.New();
   int _executing;
   bool _bestEffortExecuting;
   ulong _newestConnectionNumber;
   ServerConnection? _newestConnection;

   internal bool TrySupersedeWith(ServerConnection connection, ulong connectionNumber)
   {
      ServerConnection? superseded = null;
      var isNewest = _state.Update(() =>
      {
         if(connectionNumber <= _newestConnectionNumber) return false;
         _newestConnectionNumber = connectionNumber;
         superseded = _newestConnection;
         _newestConnection = connection;
         return true;
      });
      superseded?.Close();
      return isNewest;
   }

   internal async Task<bool> TryExecuteAsync(bool bestEffort, Func<Task> dispatch, CancellationToken admissionToken)
   {
      //refactor: DeliveringPublisherInstances handles one best-effort tevent of a publisher at a time, across all its instances,
      //   which covers this gate of one best-effort execution per client instance. The gate could go, and with it the
      //   transport's knowledge of which request kind is best-effort.
      try
      {
         await _state.UpdateWhenAsync(() => _executing < ExchangeFraming.Window && (!bestEffort || !_bestEffortExecuting), () =>
         {
            _executing++;
            if(bestEffort) _bestEffortExecuting = true;
         }, admissionToken).caf();
      }
      catch(OperationCanceledException) when(admissionToken.IsCancellationRequested) { return false; }
      try
      {
         if(admissionToken.IsCancellationRequested) return false;
         await dispatch().caf();
         return true;
      }
      finally
      {
         _state.Update(() =>
         {
            _executing--;
            if(bestEffort) _bestEffortExecuting = false;
         });
      }
   }
}
