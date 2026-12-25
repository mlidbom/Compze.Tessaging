using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Threading.ResourceAccess;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.TessageBus._private.Outbox;

partial class Outbox
{
   internal sealed class Numbering : IDisposable
   {
      //todo: A specification planned with the rounds is missing: that a numbering reads only after it holds the numbering row's
      //   lock, which a read from an earlier snapshot broke on PostgreSQL in a prototype.
      const int MaxRowsPerRound = 500;

      readonly ITessageStorage _storage;
      readonly ITessagesInFlightTracker _tessagesInFlightTracker;
      readonly ITaskRunner _taskRunner;
      readonly IThreadShared<Rounds> _rounds = IThreadShared.New(new Rounds());
      readonly AutoResetEvent _wake = new(false);
      readonly CancellationTokenSource _stopping = new();
      Task? _loop;

      sealed class Rounds
      {
         internal bool IsRoundPending;
         internal bool IsStopped;
         internal readonly Dictionary<EndpointId, TessagingConnection.ExactlyOnceDeliveryStream> Streams = [];
      }

      internal Numbering(ITessageStorage storage, ITessagesInFlightTracker tessagesInFlightTracker, ITaskRunner taskRunner)
      {
         _storage = storage;
         _tessagesInFlightTracker = tessagesInFlightTracker;
         _taskRunner = taskRunner;
      }

      internal void Start()
      {
         State.Assert(_loop == null);
         _loop = _taskRunner.RunOnNamedThreadAsync("OutboxNumbering", Loop);
      }

      internal void OnCommitted() => RequestRound();

      internal void Register(EndpointId receiverId, TessagingConnection.ExactlyOnceDeliveryStream stream)
      {
         _rounds.Locked(it => it.Streams[receiverId] = stream);
         RequestRound();
      }

      internal void Unregister(EndpointId receiverId, TessagingConnection.ExactlyOnceDeliveryStream stream) =>
         _rounds.Locked(it =>
         {
            if(it.Streams.TryGetValue(receiverId, out var registered) && registered == stream) it.Streams.Remove(receiverId);
         });

      void RequestRound()
      {
         if(_rounds.Locked(it =>
         {
            if(it.IsStopped) return false;
            MarkRoundPending(it);
            return true;
         })) _wake.Set();
      }

      void MarkRoundPending(Rounds rounds)
      {
         if(rounds.IsRoundPending) return;
         rounds.IsRoundPending = true;
         _tessagesInFlightTracker.OutboxNumberingRoundRequested();
      }

      void Loop()
      {
         try
         {
            while(true)
            {
               WaitHandle.WaitAny([_wake, _stopping.Token.WaitHandle]);
               _stopping.Token.ThrowIfCancellationRequested();
               RunRound();
            }
         }
         catch(OperationCanceledException) when(_stopping.IsCancellationRequested) {}
      }

      void RunRound()
      {
         //A second wake signal can arrive before the first round clears the pending flag.
         var wasRoundPending = _rounds.Locked(it =>
         {
            var wasPending = it.IsRoundPending;
            it.IsRoundPending = false;
            return wasPending;
         });
         try
         {
            //todo: The round could take the stop's token, _stopping's: the connection pools now report a cancelled command as an
            //   OperationCanceledException on every database, which Loop takes for the stop. Without it, a stop waits for a statement of the
            //   round that the database server holds, such as one that waits for a lock.
#pragma warning disable VSTHRD002 // Waiting on the dedicated numbering thread blocks no thread-pool thread.
            var round = _storage.NumberCommittedTessagesAsync(MaxRowsPerRound, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
            _rounds.Locked(it =>
            {
               foreach(var receiverTessages in round.DeliverableTessages.GroupBy(numberedTessage => numberedTessage.ReceiverId))
                  if(it.Streams.TryGetValue(receiverTessages.Key, out var stream)) stream.Enqueue([..receiverTessages.Select(numberedTessage => numberedTessage.Tessage)]);
               if(round.HasUnnumberedTessages)
               {
                  MarkRoundPending(it);
                  _wake.Set();
               }
            });
         }
         finally
         {
            if(wasRoundPending) _tessagesInFlightTracker.OutboxNumberingRoundEnded();
         }
      }

      internal async Task StopAsync()
      {
         await _stopping.CancelAsync().caf();
         if(_loop != null) await _loop.caf();
         if(_rounds.Locked(it =>
         {
            it.IsStopped = true;
            var wasPending = it.IsRoundPending;
            it.IsRoundPending = false;
            return wasPending;
         })) _tessagesInFlightTracker.OutboxNumberingRoundEnded();
      }

      public void Dispose()
      {
         State.Assert(_loop is null or { IsCompleted: true });
         _wake.Dispose();
         _stopping.Dispose();
      }
   }
}
