using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints;
using Compze.Internals.Logging;
using Compze.Tessaging.TessageBus._private.Outbox;
using Compze.Threading.ResourceAccess;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.TessagesInFlight;


namespace Compze.Tessaging._private.Routing;

partial class TessagingConnection
{
   internal class ExactlyOnceDeliveryStream : IDisposable
   {
      internal class Factory
      {
         readonly Outbox.ITessageStorage _tessageStorage;
         readonly Outbox.Numbering _numbering;
         readonly Outbox.Cleanup _cleanup;

         internal Factory(Outbox.ITessageStorage tessageStorage, Outbox.Numbering numbering, Outbox.Cleanup cleanup)
         {
            _tessageStorage = tessageStorage;
            _numbering = numbering;
            _cleanup = cleanup;
         }

         internal ExactlyOnceDeliveryStream Create(TessagingConnection connection) => new(connection, _tessageStorage, _numbering, _cleanup);
      }

      const int MaxBatchSize = 100;

      const long MaxBatchBodyCharacters = 1_000_000;

      readonly TessagingConnection _connection;
      readonly Outbox.ITessageStorage _tessageStorage;
      readonly Outbox.Numbering _numbering;
      readonly Outbox.Cleanup _cleanup;
      //Keyed by delivery stream sequence number. The send loop always sends the undelivered tessage with the lowest number first.
      //A tessage whose number is already in the queue is not added again.
      readonly IThreadShared<SortedDictionary<long, TransportTessage.Outgoing>> _queue = IThreadShared.New(new SortedDictionary<long, TransportTessage.Outgoing>());
      readonly AutoResetEvent _signal = new(false);
      Task? _sendLoop;
      int _consecutiveFailures;

      internal bool HasFailedToReachPeer => _hasFailedToReachPeer;
      volatile bool _hasFailedToReachPeer;

      UnrecordedAdmission? _unrecordedAdmission;

      readonly TessageHolderStep _step = new("waiting for its send loop to start");
      readonly IDeduplicatingFailureReporter<TessageId> _deliveryFailures;

      internal ExactlyOnceDeliveryStream(TessagingConnection connection, Outbox.ITessageStorage tessageStorage, Outbox.Numbering numbering, Outbox.Cleanup cleanup)
      {
         _connection = connection;
         _tessageStorage = tessageStorage;
         _numbering = numbering;
         _cleanup = cleanup;
         _deliveryFailures = IDeduplicatingFailureReporter.New<TessageId>(
            onFailure: (tessageId, failure) => this.Log().Warning(failure, $"Delivery of tessage {tessageId} to endpoint {_connection.EndpointInformation.Id} failed. It is retried with increasing delays. Consecutive identical failures are logged only once. The next successful delivery is logged too."),
            onRecovery: tessageId => this.Log().Info($"Delivered tessage {tessageId} to endpoint {_connection.EndpointInformation.Id}, after failed deliveries."));
      }

      internal void Enqueue(IReadOnlyList<TransportTessage.Outgoing> transportTessages)
      {
         _queue.Locked(queue =>
         {
            foreach(var transportTessage in transportTessages) EnqueueIfAbsent(queue, transportTessage);
         });
         _signal.Set();
      }

      void EnqueueIfAbsent(SortedDictionary<long, TransportTessage.Outgoing> queue, TransportTessage.Outgoing transportTessage)
      {
         var sequenceNumber = transportTessage.DeliveryStreamSequenceNumber._assert().NotNull().Value;
         if(queue.TryGetValue(sequenceNumber, out var alreadyQueued))
         {
            //The outbox's numbering assigns each sequence number to exactly one tessage. So this can only be the same tessage,
            //enqueued both by a numbering round and by the loading of the recovery backlog.
            State.Assert(alreadyQueued.TessageId == transportTessage.TessageId);
            return;
         }
         queue.Add(sequenceNumber, transportTessage);
         _connection._tessagesInFlightTracker.ExactlyOnceDeliveryQueued(transportTessage, _connection.EndpointInformation.Id, _step);
      }

      internal void Start()
      {
         //The router still holds its monitor. So once the route is visible, the loading of its backlog is already registered as
         //work in flight.
         _connection._tessagesInFlightTracker.ExactlyOnceBacklogLoadStarted();
         //Registered before the backlog is loaded. The tessages that the outbox numbers from now on are enqueued here, and those
         //that it numbered earlier are in the backlog.
         _registeredReceiverId = _connection.EndpointInformation.Id;
         _numbering.Register(_registeredReceiverId, this);
         try { _sendLoop = _connection._taskRunner.RunOnNamedThreadAsync($"ExactlyOnceDelivery-{_connection.EndpointInformation.Id.Value:N}", SendLoop); }
         catch
         {
            _connection._tessagesInFlightTracker.ExactlyOnceBacklogLoadFinished();
            throw;
         }
      }

      internal Task AwaitSendLoopTerminationAsync() => _sendLoop ?? Task.CompletedTask;

      //Tessages are delivered in order also after a recovery. Each tessage of the backlog is enqueued at its delivery stream
      //sequence number, so the send loop starts with the oldest undelivered tessage. The queue is sorted by sequence number, so
      //the order of enqueueing doesn't matter, even if a numbering round enqueues tessages during this load. A row that has no
      //sequence number yet is not in the backlog: the next numbering round enqueues it. The stored body is sent as it is and
      //never deserialized here, because this process may no longer be able to read a body that its receiver can read.
      void LoadUndeliveredTessages()
      {
         _step.StartStep("loading the tessages to the receiver that the endpoint's earlier processes did not deliver");
         //The stream deliberately runs synchronously, on a dedicated thread. It always sends the tessages at the head of its
         //queue, and nothing after them until they have been delivered. It blocks its thread on the storage's asynchronous calls,
         //as it does on the transport's below.
#pragma warning disable VSTHRD002 // Runs on the delivery stream's own thread, before it sends its first tessage.
         var undelivered = _tessageStorage.GetUndeliveredTessagesForEndpointAsync(_connection.EndpointInformation.Id, _connection._cancellationSource.Token).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
         if(undelivered.Count == 0) return;

         this.Log().Info($"Loading {undelivered.Count} undelivered tessage(s) for recovery to endpoint {_connection.EndpointInformation.Id}");
         _connection._cancellationSource.Token.ThrowIfCancellationRequested();
         Enqueue([..undelivered.Where(it => it.DeliveryStreamSequenceNumber != null)
                               .Select(it => new TransportTessage.Outgoing(it.TypeId, it.SerializedTessage, it.TessageId, it.DeliveryStreamSequenceNumber))]);
      }

      void SendLoop()
      {
         this.Log().Info($"Started exactly-once delivery loop for endpoint {_connection.EndpointInformation.Id}");

         try
         {
            try { LoadUndeliveredTessages(); }
            finally { _connection._tessagesInFlightTracker.ExactlyOnceBacklogLoadFinished(); }
            while(!_connection._cancellationSource.IsCancellationRequested)
            {
               var batch = _queue.Locked(GetNextBatch);

               if(batch.Count == 0)
               {
                  _step.StartStep("waiting for the signal that there is a tessage to deliver");
                  WaitHandle.WaitAny([_signal, _connection._cancellationSource.Token.WaitHandle]);
                  continue;
               }

               var attempt = TrySend(batch);
               if(attempt == DeliveryAttemptResult.Delivered)
               {
                  _queue.Locked(queue =>
                  {
                     foreach(var delivered in batch)
                     {
                        queue.Remove(delivered.DeliveryStreamSequenceNumber._assert().NotNull().Value);
                        _connection._tessagesInFlightTracker.ExactlyOnceDeliveryCompleted(delivered, _connection.EndpointInformation.Id);
                     }
                  });

                  _consecutiveFailures = 0;
               } else if(attempt == DeliveryAttemptResult.RetryImmediately)
               {
                  _consecutiveFailures = 0;
               } else
               {
                  _consecutiveFailures++;
                  var backoff = TimeSpan.FromSeconds(0.5 * Math.Pow(2, Math.Min(_consecutiveFailures - 1, 7)));
                  _step.StartStep("waiting before the next delivery attempt, after a failed delivery", batch[0].TessageId);
                  this.Log().Debug($"Backing off exactly-once delivery to endpoint {_connection.EndpointInformation.Id} for {backoff.TotalSeconds:F1}s (consecutive failures: {_consecutiveFailures})");
                  WaitHandle.WaitAny([_signal, _connection._cancellationSource.Token.WaitHandle], backoff);
               }
            }
         }
         //The stop cancelled an in-flight send, or disposed what it used. Any other such exception is a failure, and fatal.
         catch(OperationCanceledException) when(_connection._cancellationSource.IsCancellationRequested) {}
         catch(ObjectDisposedException) when(_connection._cancellationSource.IsCancellationRequested) {}

         this.Log().Info($"Stopped exactly-once delivery loop for endpoint {_connection.EndpointInformation.Id}");
      }

      enum DeliveryAttemptResult
      {
         Delivered,

         RetryWithBackoff,

         RetryImmediately
      }

      static IReadOnlyList<TransportTessage.Outgoing> GetNextBatch(SortedDictionary<long, TransportTessage.Outgoing> queue)
      {
         var batch = new List<TransportTessage.Outgoing>();
         var bodyCharacters = 0L;
         foreach(var (sequenceNumber, tessage) in queue)
         {
            if(batch.Count > 0 && (sequenceNumber != batch[^1].DeliveryStreamSequenceNumber + 1
                                || batch.Count == MaxBatchSize
                                || bodyCharacters + tessage.Body.Length > MaxBatchBodyCharacters)) break;
            batch.Add(tessage);
            bodyCharacters += tessage.Body.Length;
         }
         return batch;
      }

      DeliveryAttemptResult TrySend(IReadOnlyList<TransportTessage.Outgoing> batch)
      {
         var pending = batch[0];
#pragma warning disable VSTHRD002 // On the delivery stream's own named thread (RunOnNamedThreadAsync): the waits block no thread-pool thread.
         //Stranding can change the predecessor between delivery attempts. Recompute it from storage
         //so a retry after rejection declares the current predecessor.
         _step.StartStep("reading the delivery stream sequence number of its predecessor", pending.TessageId);
         var sequenceNumber = pending.DeliveryStreamSequenceNumber._assert().NotNull().Value;
         var recordedPredecessorSequenceNumber = _tessageStorage.GetDeliveryStreamPredecessorSequenceNumberAsync(_connection.EndpointInformation.Id, sequenceNumber, _connection._cancellationSource.Token).GetAwaiter().GetResult();
         var predecessorSequenceNumber = Math.Max(recordedPredecessorSequenceNumber, _unrecordedAdmission?.GetPredecessorOf(sequenceNumber) ?? 0);
         _step.StartStep(batch.Count == 1 ? "posting it to the receiver" : $"posting it to the receiver, with the {batch.Count - 1} tessages after it", pending.TessageId);
         try
         {
            _connection._transportMessagePoster.PostAsync(PairWithPredecessors(batch, predecessorSequenceNumber), _connection.Destination, _connection._cancellationSource.Token).GetAwaiter().GetResult();
         }
         //The peer is unreachable, or responded with a failure, such as rejecting the tessage until its predecessor has arrived.
         //This endpoint can only try again until the peer has resolved it. If the peer already has the tessage, it ignores the
         //copy.
         catch(PeerExchangeFailedException exception)
         {
            //If the stop interrupted the send, this is not a delivery failure. The tessage remains undelivered in the outbox, and
            //is delivered after the next start.
            _connection._cancellationSource.Token.ThrowIfCancellationRequested();
            _hasFailedToReachPeer = exception.IsPeerUnreachable;
            _connection.OnRequestFailed(exception);
            _deliveryFailures.Report(pending.TessageId, exception);
            _step.StartStep("recording that its delivery failed", pending.TessageId);
            _tessageStorage.RecordDeliveryFailureAsync(pending.TessageId, _connection.EndpointInformation.Id, exception, _connection._cancellationSource.Token).GetAwaiter().GetResult();
            if(!HasReceiverAdmittedBeyondPredecessor(exception, predecessorSequenceNumber, out var lastAdmitted)) return DeliveryAttemptResult.RetryWithBackoff;

            State.Assert(lastAdmitted < sequenceNumber, $"Endpoint {_connection.EndpointInformation.Id} rejected the tessage with sequence number {sequenceNumber} in the delivery stream to it, but reported {lastAdmitted} as the sequence number of the last tessage that it has admitted. So it already has the rejected tessage, and should not have rejected it.");
            _step.StartStep("recording the receipt of the last tessage that its receiver reported as admitted", pending.TessageId);
            var isRecorded = _tessageStorage.TryMarkStrandedTessageAsReceivedAsync(_connection.EndpointInformation.Id, lastAdmitted, _connection._cancellationSource.Token).GetAwaiter().GetResult();
            if(!isRecorded) AcceptUnrecordedAdmission(new UnrecordedAdmission(lastAdmitted, sequenceNumber));
            return DeliveryAttemptResult.RetryImmediately;
         }

         this.Log().Debug($"Delivered {batch.Count} tessage(s), the first {pending.TessageId}, to endpoint {_connection.EndpointInformation.Id}");
         _hasFailedToReachPeer = false;
         _deliveryFailures.ReportSuccess(pending.TessageId);
         _unrecordedAdmission = null;
         //The peer confirmed that it has stored the tessages. Their rows for this receiver must be marked as received before the
         //stream ends.
         _step.StartStep(batch.Count == 1 ? "marking it as received" : $"marking it as received, with the {batch.Count - 1} tessages after it", pending.TessageId);
         _tessageStorage.MarkAsReceivedAsync([..batch.Select(it => it.TessageId)], _connection.EndpointInformation.Id).GetAwaiter().GetResult();
         _cleanup.RequestCleanup(_connection.EndpointInformation.Id);
#pragma warning restore VSTHRD002
         return DeliveryAttemptResult.Delivered;
      }

      static bool HasReceiverAdmittedBeyondPredecessor(PeerExchangeFailedException failure, long declaredPredecessorSequenceNumber, out long lastAdmitted)
      {
         //bug: of a batch the receiver admitted, whose acknowledgement was lost, and whose rows were then stranded, only the last is recorded as
         //   received: the others stay recorded as stranded and never delivered, though the receiver has them. The guarantee holds, since
         //   stranded rows are never delivered again, but this endpoint's record of them is wrong. Only the receiver knows which it
         //   admitted, so a fix needs it to say which of this endpoint's stranded sequence numbers it holds.
         lastAdmitted = failure.CallerException is DeliveryRejectedAwaitingPredecessorException rejection ? rejection.LastAdmittedSequenceNumber : 0;
         return lastAdmitted > declaredPredecessorSequenceNumber;
      }

      sealed class UnrecordedAdmission(long lastAdmitted, long rejected)
      {
         readonly long _rejected = rejected;
         internal long LastAdmitted { get; } = lastAdmitted;

         internal long? GetPredecessorOf(long sequenceNumber) => sequenceNumber == _rejected ? LastAdmitted : null;
      }

      void AcceptUnrecordedAdmission(UnrecordedAdmission admission)
      {
         _unrecordedAdmission = admission;
         this.Log().Warning($"Endpoint {_connection.EndpointInformation.Id} reports that it has already received the tessage with sequence number {admission.LastAdmitted} from this endpoint, but this endpoint has no record of a tessage with that number. One possible cause is that the tessage has been deleted from the outbox. "
                          + "Delivery continues with the tessages after it, once each and in order.");
      }

      static IReadOnlyList<(TransportTessage.Outgoing Tessage, long PredecessorSequenceNumber)> PairWithPredecessors(IReadOnlyList<TransportTessage.Outgoing> batch, long firstPredecessorSequenceNumber) =>
         [..batch.Select((tessage, index) => (tessage, index == 0 ? firstPredecessorSequenceNumber : batch[index - 1].DeliveryStreamSequenceNumber._assert().NotNull().Value))];

      EndpointId? _registeredReceiverId;

      public void Dispose()
      {
         if(_registeredReceiverId != null) _numbering.Unregister(_registeredReceiverId, this);
         _signal.Dispose();
      }
   }
}
