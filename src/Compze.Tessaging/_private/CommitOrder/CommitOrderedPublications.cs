using System.Transactions;
using Compze.Internals.Contracts;
using Compze.Internals.TransactionsBX;

namespace Compze.Tessaging._private.CommitOrder;

abstract class CommitOrderedPublications : VolatileTransactionParticipant
{
   internal void EnlistInUnitOfWork()
   {
      var unitOfWork = Transaction.Current._assert().NotNull();
      //This participant must prepare after the participants that enlist during prepare, because they write then, and before the
      //database commits. That is when an ordinary volatile participant prepares, which is enlisted without options. An experiment
      //with System.Transactions in .NET 11 showed this order, both with a durable database enlistment and with a promotable one,
      //which the database drivers use: first the participants that enlist during prepare, then the ordinary participants, and
      //then the database commits. The participants are notified of the commit before the transaction completes (2026-12-14).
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
