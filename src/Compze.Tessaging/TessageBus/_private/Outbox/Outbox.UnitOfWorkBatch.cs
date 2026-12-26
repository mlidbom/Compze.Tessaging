using System.Transactions;
using Compze.Internals.Contracts;
using Compze.Internals.TransactionsBX;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.TessageBus._private.Outbox;

partial class Outbox
{
   sealed class UnitOfWorkBatch : VolatileTransactionParticipant
   {
      readonly Outbox _outbox;
      readonly string _transactionId;
      readonly List<PendingWrite> _pendingWrites = [];
      bool _hasStartedWriting;

      internal UnitOfWorkBatch(Outbox outbox, string transactionId) : base(EnlistmentOptions.EnlistDuringPrepareRequired)
      {
         _outbox = outbox;
         _transactionId = transactionId;
      }

      internal void EnlistInUnitOfWork()
      {
         var unitOfWork = Transaction.Current._assert().NotNull();
         EnsureEnlistedInAnyAmbientTransaction();
         AsyncWorkBeforeCommit.Register(unitOfWork, WriteRowsAsync);
         unitOfWork.TransactionCompleted += (_, completion) =>
         {
            if(completion.Transaction._assert().NotNull().TransactionInformation.Status == TransactionStatus.Committed) OnTransactionCommitted();
            else RemoveBatch();
         };
      }

      internal void Add(PendingWrite write) => _outbox._batchesByTransactionId.Locked(_ =>
      {
         State.Assert(!_hasStartedWriting, $"Tessage {write.Tessage.TessageId} was published or sent in a unit of work that had already begun to commit. The tessages of the unit of work had already been written to the outbox, so this one would not be written. Publish or send it before the unit of work commits.");
         _pendingWrites.Add(write);
      });

      async Task WriteRowsAsync()
      {
         foreach(var write in CloseAndGetPendingWrites()) await write.WriteAsync(_outbox._storage).caf();
      }

      protected override void OnPrepare()
      {
         foreach(var write in CloseAndGetPendingWrites()) write.Write(_outbox._storage);
      }

      IReadOnlyList<PendingWrite> CloseAndGetPendingWrites() => _outbox._batchesByTransactionId.Locked(_ =>
      {
         if(_hasStartedWriting) return (IReadOnlyList<PendingWrite>)[];
         _hasStartedWriting = true;
         return _pendingWrites.Where(it => it.HasDeliveries).ToList();
      });

      protected override void OnCommit() {}
      protected override void OnRollback() {}

      void OnTransactionCommitted()
      {
         try
         {
            if(_pendingWrites.Any(it => it.HasDeliveries)) _outbox._numbering.OnCommitted();
            foreach(var peerHeldDeliveries in _pendingWrites.SelectMany(it => it.HeldDeliveryPeerIds).GroupBy(it => it)) _outbox._heldTeventLog.ReportHeldTevents(peerHeldDeliveries.Key, peerHeldDeliveries.Count());
         }
         finally { RemoveBatch(); }
      }

      void RemoveBatch() => _outbox._batchesByTransactionId.Locked(it => it.Remove(_transactionId));
   }

   sealed class PendingWrite
   {
      readonly IReadOnlyList<EndpointId> _receivers;

      readonly ITessagingSqlLayer.HeldDeliveries? _heldDeliveries;

      internal PendingWrite(TransportTessage.Outgoing tessage, IReadOnlyList<EndpointId> receivers, ITessagingSqlLayer.HeldDeliveries? heldDeliveries = null)
      {
         Tessage = tessage;
         _receivers = receivers;
         _heldDeliveries = heldDeliveries;
      }

      internal TransportTessage.Outgoing Tessage { get; }

      internal bool HasDeliveries => _receivers.Count > 0 || _heldDeliveries != null;

      internal IReadOnlyList<EndpointId> HeldDeliveryPeerIds => _heldDeliveries?.PeerIds ?? [];

      internal void Write(ITessageStorage storage) => storage.SaveTessage(Tessage, _receivers, _heldDeliveries);

      internal async Task WriteAsync(ITessageStorage storage) => await storage.SaveTessageAsync(Tessage, _receivers, _heldDeliveries).caf();
   }
}
