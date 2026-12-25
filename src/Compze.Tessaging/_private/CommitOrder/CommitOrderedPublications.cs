using System.Transactions;
using Compze.Internals.Contracts;
using Compze.Internals.TransactionsBX;

namespace Compze.Tessaging._private.CommitOrder;

abstract class CommitOrderedPublications : VolatileTransactionParticipant
{
   internal void EnlistInUnitOfWork()
   {
      var unitOfWork = Transaction.Current._assert().NotNull();
      //An ordinary volatile participant, enlisted with no options, prepares after the participants that enlist during prepare,
      //which write as they prepare, and before the database commits. A probe of System.Transactions in .NET 11 showed that
      //order, with the database's enlistment durable and with it promotable, as the database drivers' is: the participants that
      //enlist during prepare run first, then ordinary participants, then the database commits. Participants receive
      //commit notifications before transaction completion (2026-12-14).
      EnsureEnlistedInAnyAmbientTransaction();
      unitOfWork.TransactionCompleted += (_, completion) =>
      {
         if(completion.Transaction._assert().NotNull().TransactionInformation.Status == TransactionStatus.Committed) OnTransactionCommitted();
         else OnTransactionNotCommitted();
      };
   }

   protected abstract void EnqueuePendingPublications();

   protected abstract void OnTransactionCommitted();

   protected abstract void OnTransactionNotCommitted();

   protected override void OnPrepare() => EnqueuePendingPublications();
   protected override void OnCommit() {}
   protected override void OnRollback() {}
}
