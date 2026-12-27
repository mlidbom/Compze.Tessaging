using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Threading.ResourceAccess;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.TessageBus._private.Outbox;

partial class Outbox
{
   internal sealed class Cleanup : IDisposable
   {
      //performance: On threadripper's durable MySQL, delivery with cleanup measured up to a fifth slower than without it
      //   in two of the seven throughput scenarios:
      //   - Ten at once in order per key: in each run, one or two cleanup statements (MySqlOutboxSqlLayer.DeleteTessagesAsync) took
      //     8 to 9 seconds in all. Each time, the update that numbers the outbox's rows took as long, and ended with it. So they
      //     probably blocked each other. Why isn't known.
      //   - One tevent after another: not explained. A guess is that deleting a tessage row has InnoDB check the dispatching rows'
      //     foreign key, and lock where such rows would be, which inserts of new rows wait for.
      //   dev_docs/measurements/deleting-handled-tessages-at-once-or-keeping-them.md, section 6, has the numbers.
      //   Magnus, 2026-12-20: "Fine tuning performance on MySql can wait."

      const int MaxTessagesPerReceiverPerPass = 500;

      static readonly TimeSpan MinPassInterval = TimeSpan.FromSeconds(1);

      readonly ITessageStorage _storage;
      readonly ITaskRunner _taskRunner;
      readonly TimeProvider _clock;
      readonly IThreadShared<Receivers> _receivers = IThreadShared.New(new Receivers());
      readonly AutoResetEvent _wake = new(false);
      readonly CancellationTokenSource _stopping = new();
      Task? _loop;

      sealed class Receivers
      {
         internal readonly HashSet<EndpointId> PendingReceiverIds = [];
         internal bool IsStopped;
      }

      internal Cleanup(ITessageStorage storage, ITaskRunner taskRunner, TimeProvider clock)
      {
         _storage = storage;
         _taskRunner = taskRunner;
         _clock = clock;
      }

      internal void Start()
      {
         State.Assert(_loop == null);
         _loop = _taskRunner.RunOnNamedThreadAsync("OutboxCleanup", Loop);
      }

      internal void RequestCleanup(EndpointId receiverId)
      {
         if(_receivers.Locked(it =>
         {
            if(it.IsStopped) return false;
            it.PendingReceiverIds.Add(receiverId);
            return true;
         })) _wake.Set();
      }

      void Loop()
      {
         try
         {
            while(true)
            {
               WaitHandle.WaitAny([_wake, _stopping.Token.WaitHandle]);
               _stopping.Token.ThrowIfCancellationRequested();
               foreach(var receiverId in _receivers.Locked(DrainPendingReceiverIds))
               {
                  _stopping.Token.ThrowIfCancellationRequested();
                  CleanUpReceiver(receiverId);
               }
               WaitOnCleanupThread(Task.Delay(MinPassInterval, _clock, _stopping.Token));
            }
         }
         catch(OperationCanceledException) when(_stopping.IsCancellationRequested) {}

         static IReadOnlyList<EndpointId> DrainPendingReceiverIds(Receivers receivers)
         {
            var receiverIds = receivers.PendingReceiverIds.ToList();
            receivers.PendingReceiverIds.Clear();
            return receiverIds;
         }
      }

      void CleanUpReceiver(EndpointId receiverId)
      {
         //todo: The batch could take the stop's token, _stopping's: the connection pools now report a cancelled command as an
         //   OperationCanceledException on every database, which Loop takes for the stop. Without it, a stop waits for a statement of the
         //   batch that the database server holds, such as one that waits for a lock.
         if(WaitOnCleanupThread(_storage.DeleteReceivedTessagesExceptRequiredPredecessorsAsync(receiverId, MaxTessagesPerReceiverPerPass, CancellationToken.None)) == MaxTessagesPerReceiverPerPass) RequestCleanup(receiverId);
      }

#pragma warning disable VSTHRD002 // Waiting on the dedicated cleanup thread blocks no thread-pool thread.
      static void WaitOnCleanupThread(Task task) => task.GetAwaiter().GetResult();
      static TResult WaitOnCleanupThread<TResult>(Task<TResult> task) => task.GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

      internal async Task StopAsync()
      {
         _receivers.Locked(it => it.IsStopped = true);
         await _stopping.CancelAsync().caf();
         if(_loop != null) await _loop.caf();
      }

      public void Dispose()
      {
         State.Assert(_loop is null or { IsCompleted: true });
         _wake.Dispose();
         _stopping.Dispose();
      }
   }
}
