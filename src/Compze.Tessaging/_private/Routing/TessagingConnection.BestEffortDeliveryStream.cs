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
         //Resolved here rather than at construction: a required
         //peer discovered for the first time has its held tevents resolved against its just-learned subscriptions before draining
         //starts. The router recorded the advertisement in the peer registry before this runs (ConnectAsync), which is the
         //ordering the delivery leg's queues-before-registry read relies on.
         _peerQueue = _queues.GetConnectedPeerQueue(_connection.EndpointInformation);

         //Attached here, synchronously, before the loop's thread exists - the router adds this connection and starts its
         //delivery under one hold of its monitor, so by the time anything can route a publish to the peer its queue accepts.
         //Attaching from inside the loop instead made the queue start accepting only once a freshly spawned thread
         //got scheduled, and an unqueued peer's tevents published in that window were dropped with the connection live.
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

         this.Log().Info($"Best-effort delivery to endpoint {_connection.EndpointInformation.Id} stopped. The {unsentTessages.Count} tessage(s) that were still queued are dropped, because the endpoint is declared as an unqueued peer.");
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
               //Dequeued before sending, never peeked: nothing on this tier is ever re-sent - there is no receiver dedup to
               //make a re-send safe - so a tessage whose delivery attempt fails is gone rather than risked twice.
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
               //The peer isn't there, or responded with a failure of its own: the failure policies below are the best-effort tier's
               //handling of both. Any other failure is this endpoint's own, and fatal: it propagates out of the send loop.
               catch(PeerExchangeFailedException exception)
               {
                  //Shutdown cancelled the in-flight send: exit the loop rather than treating it as a delivery failure to drop or pause on.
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
         this.Log().Warning(exception, $"Best-effort delivery to endpoint {_connection.EndpointInformation.Id} failed. The failed tessage {failedTessage.TessageId} and the {droppedBacklog.Count} tessage(s) queued after it are dropped, because the endpoint is declared as an unqueued peer. It receives only tessages that are published from now on.");

         foreach(var dropped in droppedBacklog)
            _connection._tessagesInFlightTracker.BestEffortDeliveryEnded(dropped, _connection.EndpointInformation.Id);
         _attachment!.NotifyDeliveryStartedOrResumed();
      }

      void DropInFlightTessageAndPauseUntilProbeSucceeds(TransportTessage.Outgoing failedTessage, Exception exception)
      {
         this.Log().Warning(exception, $"Best-effort delivery to endpoint {_connection.EndpointInformation.Id} failed. The failed tessage {failedTessage.TessageId} is dropped, because sending it again could deliver it twice. The tessages queued after it are delivered when the endpoint responds again.");

         _consecutiveProbeFailures = 0;
         var failedProbes = IDeduplicatingFailureReporter.New(probeFailure => this.Log().Warning(probeFailure, $"Probing endpoint {_connection.EndpointInformation.Id} failed. Best-effort delivery to it stays paused, and the probe is retried with increasing delays. Consecutive identical failures are logged only once. The next successful probe is logged too."));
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
               this.Log().Info($"Endpoint {_connection.EndpointInformation.Id} responded to the probe. Best-effort delivery resumes with the queued tessages.");
               return;
            }
            //The peer is still not there, or still failing: exactly what is being waited out. Any other failure is fatal.
            catch(PeerExchangeFailedException probeException)
            {
               //Shutdown cancelled the probe: exit rather than counting it as the peer still being unreachable.
               _connection._cancellationSource.Token.ThrowIfCancellationRequested();
               _hasFailedToReachPeer = probeException.IsPeerUnreachable;
               _consecutiveProbeFailures++;
               failedProbes.Report(probeException);
            }
         }
      }
   }
}
