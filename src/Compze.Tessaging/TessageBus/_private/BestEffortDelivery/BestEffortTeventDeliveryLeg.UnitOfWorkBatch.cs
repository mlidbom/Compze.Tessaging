using Compze.Internals.Contracts;
using Compze.Tessaging._private.CommitOrder;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.TessageBus._private.BestEffortDelivery;

partial class BestEffortTeventDeliveryLeg
{
   sealed class Publication
   {
      internal Publication(TransportTessage.Outgoing envelope, IReadOnlyList<BestEffortTeventQueues.PeerQueue> reservations, long attachmentNumber, Type wrapperType)
      {
         Envelope = envelope;
         PendingReservations = new Queue<BestEffortTeventQueues.PeerQueue>(reservations);
         AttachmentNumber = attachmentNumber;
         WrapperType = wrapperType;
      }

      internal TransportTessage.Outgoing Envelope { get; }

      internal Queue<BestEffortTeventQueues.PeerQueue> PendingReservations { get; }

      internal long AttachmentNumber { get; }

      internal Type WrapperType { get; }
   }

   sealed class UnitOfWorkBatch : CommitOrderedPublications
   {
      readonly BestEffortTeventDeliveryLeg _leg;
      readonly string _transactionId;
      readonly List<Publication> _publications;
      readonly List<(BestEffortTeventQueues.PeerQueue Queue, CommitOrderedQueue<TransportTessage.Outgoing>.Position Position)> _positions = [];
      bool _hasStartedEnqueuing;

      internal UnitOfWorkBatch(BestEffortTeventDeliveryLeg leg, string transactionId, Publication firstPublication)
      {
         _leg = leg;
         _transactionId = transactionId;
         _publications = [firstPublication];
      }

      internal void Add(Publication publication)
      {
         State.Assert(!_hasStartedEnqueuing, $"Best-effort tevent {publication.Envelope.TessageId} was published in a unit of work that had already prepared to commit. The unit of work's tevents had already been queued for subscribers, so this tevent could be delivered only out of order. Publish it before the unit of work commits.");
         _publications.Add(publication);
      }

      protected override void EnqueuePendingPublications()
      {
         var publications = _leg._batchesByTransactionId.Locked(_ =>
         {
            _hasStartedEnqueuing = true;
            return _publications.ToList();
         });
         foreach(var publication in publications)
            while(publication.PendingReservations.TryDequeue(out var queue))
            {
               _leg._tessagesInFlightTracker.BestEffortDeliveryQueued(publication.Envelope, queue.PeerId);
               if(queue.EnqueueReservedTevent(publication.Envelope) is {} position) _positions.Add((queue, position));
               else _leg._tessagesInFlightTracker.BestEffortDeliveryEnded(publication.Envelope, queue.PeerId);
            }
      }

      protected override void OnTransactionCommitted()
      {
         try
         {
            //If a queue has been cleared, the positions that it dropped have already been reported.
            foreach(var (queue, position) in _positions) queue.Commit(position);
            foreach(var publication in _publications) _leg._attachments.CheckNewSubscribersOnCommit(publication.AttachmentNumber, publication.WrapperType);
         }
         finally { RemoveBatch(); }
      }

      protected override void OnTransactionNotCommitted()
      {
         try
         {
            foreach(var (queue, position) in _positions)
               foreach(var withdrawn in queue.Withdraw(position))
                  _leg._tessagesInFlightTracker.BestEffortDeliveryEnded(withdrawn, queue.PeerId);
            foreach(var publication in _publications)
               while(publication.PendingReservations.TryDequeue(out var queue))
                  queue.ReleaseReservation();
         }
         finally { RemoveBatch(); }
      }

      void RemoveBatch() => _leg._batchesByTransactionId.Locked(it => it.Remove(_transactionId));
   }
}
