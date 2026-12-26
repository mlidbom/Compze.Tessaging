using Compze.Internals.Logging;
using Compze.Tessaging.TessageBus._private.BestEffortDelivery;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;

namespace Compze.Tessaging._private.Routing;

partial class TessagingConnection
{
   internal class BestEffortDeliveryStream
   {
      internal class Factory
      {
         readonly BestEffortTeventQueues _queues;

         readonly BestEffortAttachments _attachments;
         internal Factory(BestEffortTeventQueues queues, BestEffortAttachments attachments)
         {
            _queues = queues;
            _attachments = attachments;
         }

         internal BestEffortDeliveryStream Create(TessagingConnection connection) => new(connection, _queues, _attachments);
      }

      readonly TessagingConnection _connection;
      readonly BestEffortTeventQueues _queues;
      BestEffortTeventQueues.PeerQueue _peerQueue = null!;
      Task? _sendLoop;
      int _consecutiveProbeFailures;

      internal bool HasFailedToReachPeer => _hasFailedToReachPeer;
      volatile bool _hasFailedToReachPeer;

      readonly BestEffortAttachments _attachments;
      BestEffortAttachment? _attachment;
      internal bool ConsumeRediscoveryRequest() => _attachment?.ConsumeRediscoveryRequest() == true;

      BestEffortDeliveryStream(TessagingConnection connection, BestEffortTeventQueues queues, BestEffortAttachments attachments)
      {
         _attachments = attachments;
         _connection = connection;
         _queues = queues;
      }

      internal void Start()
      {
         //The queue is resolved here and not in the constructor. When a required peer is discovered for the first time, this
         //filters the tevents held for it by the subscriptions that are now known, before delivery starts. The router has already
         //recorded the advertisement in the peer registry (ConnectAsync). The delivery leg relies on that order, because it reads
         //the queues before the registry.
         _peerQueue = _queues.GetConnectedPeerQueue(_connection.EndpointInformation);

         //Attached here, before the send loop's thread exists. The router adds this connection and starts its delivery while it
         //holds its monitor, so the queue accepts tevents before any publication can be routed to the peer. When the send loop
         //attached the stream instead, the queue accepted tevents only once the new thread was running. Tevents published to an
         //unqueued peer before that were dropped, although the connection was live.
         _peerQueue.AttachDrainingStream();
         _attachment = _attachments.Attach(_connection.EndpointInformation, _connection.RemoteAddress, _connection._endpointDiscoveryQueryTransport, _connection._taskRunner, _connection._cancellationSource.Token);
         _sendLoop = _connection._taskRunner.RunOnNamedThreadAsync($"BestEffortDelivery-{_connection.EndpointInformation.Id.Value:N}", SendLoop);
      }

      ///<summary>Drops the queued tessages if offline queueing is disabled for the peer.</summary>
      internal void DetachFromPeerQueue()
      {
         _attachments.Detach(_connection.EndpointInformation.Id);
         _peerQueue.DetachDrainingStream();
         if(!_peerQueue.IsOfflineQueueingDisabled) return;

         var unsentTessages = _peerQueue.DequeueAll();
         if(unsentTessages.Count == 0) return;

         this.Log().Info($"Delivery to unqueued endpoint {_connection.EndpointInformation.Id} stopped with {unsentTessages.Count} tessage(s) still queued: they are dropped rather than queued for the peer's return - the composition declared this endpoint queues nothing for it.");
         foreach(var dropped in unsentTessages)
            _connection._tessagesInFlightTracker.BestEffortDeliveryEnded(dropped, _connection.EndpointInformation.Id);
      }

      internal Task AwaitSendLoopTerminationAsync() => Task.WhenAll(_sendLoop ?? Task.CompletedTask, _attachment?.Stopped ?? Task.CompletedTask);

      void SendLoop()
      {
         this.Log().Info($"Started best-effort delivery loop for endpoint {_connection.EndpointInformation.Id}");

         try
         {
            while(!_connection._cancellationSource.IsCancellationRequested)
            {
               //The tessage is dequeued before it is sent, and not only peeked at. The best-effort tier never sends a tessage
               //twice, because receivers don't deduplicate its tessages. If the delivery fails, the tessage is lost.
               var pending = _peerQueue.TryDequeue();

               if(pending == null)
               {
                  WaitHandle.WaitAny([_peerQueue.ReadyToDequeueSignal, _connection._cancellationSource.Token.WaitHandle]);
                  continue;
               }

               try
               {
                  Post(pending);
                  _hasFailedToReachPeer = false;
                  this.Log().Debug($"Delivered best-effort tessage {pending.TessageId} to endpoint {_connection.EndpointInformation.Id}");
               }
               //The peer is unreachable, or responded with a failure. The best-effort tier's failure policies below handle both.
               //Any other failure is this endpoint's own. It is fatal, and propagates out of the send loop.
               catch(PeerExchangeFailedException exception)
               {
                  //If the stop cancelled the send, exit the loop. This is not a delivery failure for which tessages are dropped
                  //or the stream pauses.
                  _connection._cancellationSource.Token.ThrowIfCancellationRequested();
                  _hasFailedToReachPeer = exception.IsPeerUnreachable;
                  //todo: A tevent that the subscriber rejected because it is stopping (PeerExchangeFailedException.IsPeerStopping), or that never reached it, certainly
                  //   wasn't handled. It is dropped all the same, although a queued subscriber's next process could get it, in order. Keeping it at the head of the queue
                  //   changes what best-effort delivery guarantees, so it is Magnus's to decide.
                  if(_peerQueue.IsOfflineQueueingDisabled)
                     DropUnqueuedPeerBacklog(failedTessage: pending, exception);
                  else
                     DropInFlightTessageAndPauseUntilProbeSucceeds(failedTessage: pending, exception);
               }
            }
         }
         //The stop cancelled an in-flight send or probe, or disposed what it used. Any other such exception is a failure, and fatal.
         catch(OperationCanceledException) when(_connection._cancellationSource.IsCancellationRequested) {}
         catch(ObjectDisposedException) when(_connection._cancellationSource.IsCancellationRequested) {}

         this.Log().Info($"Stopped best-effort delivery loop for endpoint {_connection.EndpointInformation.Id}");
      }

      void Post(TransportTessage.Outgoing pending)
      {
         try
         {
#pragma warning disable VSTHRD002 // On the delivery stream's own named thread (RunOnNamedThreadAsync): the wait blocks no thread-pool thread.
            _connection._transportMessagePoster.PostAsync(pending, _connection.RemoteAddress, cancellationToken: _connection._cancellationSource.Token).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
         }
         finally
         {
            _connection._tessagesInFlightTracker.BestEffortDeliveryEnded(pending, _connection.EndpointInformation.Id);
         }
      }

      void DropUnqueuedPeerBacklog(TransportTessage.Outgoing failedTessage, Exception exception)
      {
         var droppedBacklog = _peerQueue.DequeueAll();
         this.Log().Warning(exception, $"Best-effort delivery to unqueued endpoint {_connection.EndpointInformation.Id} failed: dropping the entire backlog - the failed tessage {failedTessage.TessageId} plus {droppedBacklog.Count} tessage(s) queued behind it. The subscriber resumes from tessages published after this point.");

         foreach(var dropped in droppedBacklog)
            _connection._tessagesInFlightTracker.BestEffortDeliveryEnded(dropped, _connection.EndpointInformation.Id);
         _attachment!.NotifyDeliveryStartedOrResumed();
      }

      void DropInFlightTessageAndPauseUntilProbeSucceeds(TransportTessage.Outgoing failedTessage, Exception exception)
      {
         this.Log().Warning(exception, $"Best-effort delivery to endpoint {_connection.EndpointInformation.Id} failed: the in-flight tessage {failedTessage.TessageId} is dropped - without receiver dedup a re-send could duplicate it - and the stream pauses with the remainder queued, resuming when the peer is reachable again.");

         _consecutiveProbeFailures = 0;
         var failedProbes = IDeduplicatingFailureReporter.New(probeFailure => this.Log().Warning(probeFailure, $"Probe of endpoint {_connection.EndpointInformation.Id} failed; best-effort delivery stays paused, probing again, backing off, and the log reports again only a failure that differs, and the probe the peer responds to."));
         while(!_connection._cancellationSource.IsCancellationRequested)
         {
            var backoff = TimeSpan.FromSeconds(0.5 * Math.Pow(2, Math.Min(_consecutiveProbeFailures, 7)));
            WaitHandle.WaitAny([_connection._cancellationSource.Token.WaitHandle], backoff);
            if(_connection._cancellationSource.IsCancellationRequested) return;

            try
            {
#pragma warning disable VSTHRD002 // On the delivery stream's own named thread (RunOnNamedThreadAsync): the wait blocks no thread-pool thread.
               _connection._endpointDiscoveryQueryTransport.GetAsync(new EndpointInformationQuery(), _connection.RemoteAddress, _connection._cancellationSource.Token).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
               _hasFailedToReachPeer = false;
               _attachment!.NotifyDeliveryStartedOrResumed();
               this.Log().Info($"Endpoint {_connection.EndpointInformation.Id} responded to the probe; best-effort delivery resumes with the queued remainder.");
               return;
            }
            //The peer is still unreachable, or still responds with a failure, so the stream remains paused. Any other failure is
            //fatal.
            catch(PeerExchangeFailedException probeException)
            {
               //If the stop cancelled the probe, exit, and don't count the probe as failed.
               _connection._cancellationSource.Token.ThrowIfCancellationRequested();
               _hasFailedToReachPeer = probeException.IsPeerUnreachable;
               _consecutiveProbeFailures++;
               failedProbes.Report(probeException);
            }
         }
      }
   }
}
