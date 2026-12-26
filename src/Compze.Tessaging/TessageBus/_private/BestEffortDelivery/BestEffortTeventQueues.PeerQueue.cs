using Compze.Tessaging.TessageBus.Exceptions;
using Compze.Internals.Contracts;
using Compze.Internals.Logging;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging.Peers;
using Compze.Tessaging.TessageTypes;
using Compze.Threading;
using Compze.Tessaging._private.CommitOrder;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.TessageBus._private.BestEffortDelivery;

partial class BestEffortTeventQueues
{
   internal class PeerQueue : IDisposable
   {
      readonly IMonitor _monitor = IMonitor.New();
      readonly CommitOrderedQueue<TransportTessage.Outgoing> _queue = new();
      int _reservedSlots;
      bool _isAwaitingDiscovery;
      bool _drainingStreamAttached;
      readonly AutoResetEvent _readyToDequeue = new(false);

      internal PeerQueue(EndpointId peerId, bool isAwaitingDiscovery, bool disableOfflineQueueing = false)
      {
         PeerId = peerId;
         _isAwaitingDiscovery = isAwaitingDiscovery;
         IsOfflineQueueingDisabled = disableOfflineQueueing;
      }

      internal EndpointId PeerId { get; }

      internal bool IsOfflineQueueingDisabled { get; }

      internal void AttachDrainingStream() => _monitor.Locked(() =>
      {
         State.Assert(!_drainingStreamAttached,
                      $"A peer is reached through one connection at a time, so its queue is drained by one stream at a time. A second stream attaching to the queue of {PeerId} means two live connections to one peer.");
         _drainingStreamAttached = true;
      });

      internal void DetachDrainingStream() => _monitor.Locked(() =>
      {
         State.Assert(_drainingStreamAttached, $"Cannot detach a stream from the queue for {PeerId} without an attached stream.");
         _drainingStreamAttached = false;
      });

      internal bool IsAwaitingDiscovery => _monitor.Locked(() => _isAwaitingDiscovery);

      internal WaitHandle ReadyToDequeueSignal => _readyToDequeue;

      internal void FilterHeldTeventsOnDiscovery(KnownPeer peer, ITessagesInFlightTracker tessagesInFlightTracker)
      {
         IReadOnlyList<TransportTessage.Outgoing> discarded = [];
         var matchingCount = 0;
         _monitor.Locked(() =>
         {
            if(!_isAwaitingDiscovery) return;
            _isAwaitingDiscovery = false;
            discarded = _queue.RemoveCommittedItems(tevent =>
            {
               if(!peer.IsSubscribedToWrapperType(tevent.Type.Type)) return true;
               matchingCount++;
               return false;
            });
         });

         if(matchingCount > 0 || discarded.Count > 0)
            this.Log().Info($"First contact with required peer {PeerId}: {matchingCount} held tevent(s) match its subscriptions and will deliver in publish order; {discarded.Count} held tevent(s) of types it does not subscribe to are discarded.");
         foreach(var it in discarded) tessagesInFlightTracker.BestEffortDeliveryEnded(it, PeerId);
      }

      ///<returns>False only if no stream is attached and <see cref="IsOfflineQueueingDisabled"/> is true.</returns>
      ///<exception cref="BestEffortTeventQueueOverflowException">The queue is full.</exception>
      internal bool TryReserveSlot() => _monitor.Locked(() =>
      {
         if(IsDetachedWithQueueingDisabled) return false;
         if(_queue.Count + _reservedSlots >= MaximumQueuedTeventsPerPeer)
            throw new BestEffortTeventQueueOverflowException(PeerId);
         _reservedSlots++;
         return true;
      });

      bool IsDetachedWithQueueingDisabled => IsOfflineQueueingDisabled && !_drainingStreamAttached;

      internal void ReleaseReservation() => _monitor.Locked(() =>
      {
         State.Assert(_reservedSlots > 0, () => "Cannot release a slot without a reservation.");
         _reservedSlots--;
      });

      internal CommitOrderedQueue<TransportTessage.Outgoing>.Position? EnqueueReservedTevent(TransportTessage.Outgoing transportTessage) => _monitor.Locked(() =>
      {
         State.Assert(_reservedSlots > 0, () => "Cannot enqueue a tevent without a reservation.");
         _reservedSlots--;
         return IsDetachedWithQueueingDisabled ? null : _queue.EnqueuePending([transportTessage]);
      });

      internal bool Commit(CommitOrderedQueue<TransportTessage.Outgoing>.Position position)
      {
         var committed = _monitor.Locked(() => _queue.Commit(position));
         _readyToDequeue.Set();
         return committed;
      }

      internal IReadOnlyList<TransportTessage.Outgoing> Withdraw(CommitOrderedQueue<TransportTessage.Outgoing>.Position position)
      {
         var withdrawn = _monitor.Locked(() => _queue.Withdraw(position));
         _readyToDequeue.Set();
         return withdrawn;
      }

      internal IReadOnlyList<TransportTessage.Outgoing> DequeueAll() => _monitor.Locked(() => _queue.Clear());

      internal TransportTessage.Outgoing? TryDequeue() =>
         _monitor.Locked(() => _drainingStreamAttached && _queue.TryDequeue(out var pending) ? pending : null);

      public void Dispose() => _readyToDequeue.Dispose();
   }
}
