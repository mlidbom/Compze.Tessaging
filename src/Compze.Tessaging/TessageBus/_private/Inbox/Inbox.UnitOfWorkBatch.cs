using System.Transactions;
using Compze.Internals.Contracts;
using Compze.Internals.TransactionsBX;
using Compze.Tessaging._private.Transport;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.TessageBus._private.Inbox;

partial class Inbox
{
   sealed class UnitOfWorkBatch : VolatileTransactionParticipant
   {
      readonly Inbox _inbox;
      readonly string _transactionId;
      readonly List<(HandlerExecutionEngine.Coordinator.SelfSendAdmission Admission, TransportTessage.Incoming Tessage)> _admissions = [];
      bool _hasStartedWriting;

      internal UnitOfWorkBatch(Inbox inbox, string transactionId) : base(EnlistmentOptions.EnlistDuringPrepareRequired)
      {
         _inbox = inbox;
         _transactionId = transactionId;
      }

      internal void EnlistInUnitOfWork()
      {
         var unitOfWork = Transaction.Current._assert().NotNull();
         EnsureEnlistedInAnyAmbientTransaction();
         AsyncWorkBeforeCommit.Register(unitOfWork, WriteRowsAsync);
         unitOfWork.TransactionCompleted += (_, _) => _inbox._batchesByTransactionId.Locked(it => it.Remove(_transactionId));
      }

      internal void Add(HandlerExecutionEngine.Coordinator.SelfSendAdmission admission, TransportTessage.Incoming tessage) => _inbox._batchesByTransactionId.Locked(_ =>
      {
         State.Assert(!_hasStartedWriting, $"Tommand {tessage.TessageId} was sent to the endpoint itself in a unit of work that had already begun to commit. The tessages of the unit of work had already been written to the inbox, so this one would not be written. Send it before the unit of work commits.");
         _admissions.Add((admission, tessage));
      });

      async Task WriteRowsAsync()
      {
         foreach(var (admission, tessage) in CloseAndGetPendingAdmissions())
         {
            await _inbox._storage.SaveSelfSentTessageAsync(tessage).caf();
            admission.EnqueuePendingSenderCommit(tessage);
         }
      }

      protected override void OnPrepare()
      {
         foreach(var (admission, tessage) in CloseAndGetPendingAdmissions())
         {
            _inbox._storage.SaveSelfSentTessage(tessage);
            admission.EnqueuePendingSenderCommit(tessage);
         }
      }

      IReadOnlyList<(HandlerExecutionEngine.Coordinator.SelfSendAdmission Admission, TransportTessage.Incoming Tessage)> CloseAndGetPendingAdmissions() =>
         _inbox._batchesByTransactionId.Locked(_ =>
         {
            if(_hasStartedWriting) return (IReadOnlyList<(HandlerExecutionEngine.Coordinator.SelfSendAdmission, TransportTessage.Incoming)>)[];
            _hasStartedWriting = true;
            return _admissions.ToList();
         });

      protected override void OnCommit() {}
      protected override void OnRollback() {}
   }
}
