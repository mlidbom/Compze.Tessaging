using System.Runtime.ExceptionServices;
using System.Transactions;
using Compze.Internals.Contracts;
using Compze.Internals.Contracts.Exceptions;
using Compze.Tessaging._private.CommitOrder;
using Compze.Tessaging.TessageTypes;
using Compze.UnitOfWork;
using Compze.Internals.UnitOfWork;

namespace Compze.Tessaging.Engine._private;

sealed partial class TeventObservationDispatcher
{
   sealed class UnitOfWorkBatch : CommitOrderedPublications
   {
      readonly TeventObservationDispatcher _dispatcher;
      readonly List<IPublisherTevent<ITevent>> _tevents;
      readonly List<ObserverDispatchQueue.UnitOfWorkPosition> _positions = [];
      readonly Transaction _transaction;
      StateAssertionFailedException? _unreportedPostCommitFailure;
      bool _isPrepared;

      internal UnitOfWorkBatch(TeventObservationDispatcher dispatcher, UnitOfWorkId unitOfWork, IPublisherTevent<ITevent> firstTevent)
      {
         _dispatcher = dispatcher;
         UnitOfWork = unitOfWork;
         _tevents = [firstTevent];
         _transaction = Transaction.Current._assert().NotNull().Clone();
      }

      internal UnitOfWorkId UnitOfWork { get; }

      internal void Add(IPublisherTevent<ITevent> tevent)
      {
         State.Assert(!_isPrepared, $"The {tevent.Tevent.GetType().FullName} was published in a unit of work that had prepared to commit: its tevents already had queue positions, so this one could be observed only out of order. Publish before the unit of work commits.");
         _tevents.Add(tevent);
      }

      protected override void EnqueuePendingPublications()
      {
         _dispatcher._uncommittedUnitsOfWork.Update(it =>
         {
            _isPrepared = true;
            EnqueuePendingObservations(_dispatcher.GetAllQueues());
            it.StartCommit(this);
         });
         //The handlers of TransactionCompleted run in the order in which they were registered, and if one throws, the rest don't
         //run. This handler is therefore registered last. It is registered while the transaction prepares, after the participants
         //that do their work then, such as the outbox, which can open a connection. So it runs after the handlers that dispose
         //the connections, and doesn't prevent any of them from running.
         _transaction.TransactionCompleted += (_, _) => ThrowUnreportedPostCommitFailure();
      }

      internal void EnqueuePendingObservations(IEnumerable<ObserverDispatchQueue> queues)
      {
         foreach(var queue in queues)
            if(queue.EnqueuePendingObservations(_tevents) is {} position)
               _positions.Add(position);
      }

      protected override void OnTransactionCommitted()
      {
         var positions = CompleteCommitAndGetPositions();
         try
         {
            if(!CanDispatchOrReportFailureAfterCommit()) return;
            foreach(var position in positions) position.Commit();
         }
         finally { RemoveBatch(); }
      }

      bool CanDispatchOrReportFailureAfterCommit()
      {
         try
         {
            _dispatcher.AssertDispatchAllowed(_tevents[0]);
            return true;
         }
         catch(StateAssertionFailedException failure)
         {
            if(!UnitOfWork.TryReportPostCommitFailure(failure)) _unreportedPostCommitFailure = failure;
            return false;
         }
      }

      void ThrowUnreportedPostCommitFailure()
      {
         if(_unreportedPostCommitFailure is {} failure) ExceptionDispatchInfo.Throw(failure);
      }

      protected override void OnTransactionNotCommitted()
      {
         var positions = CompleteCommitAndGetPositions();
         try
         {
            foreach(var position in positions) position.Withdraw();
         }
         finally { RemoveBatch(); }
      }

      IReadOnlyList<ObserverDispatchQueue.UnitOfWorkPosition> CompleteCommitAndGetPositions() =>
         _dispatcher._uncommittedUnitsOfWork.Update(it =>
         {
            it.EndCommit(this);
            return _positions.ToList();
         });

      void RemoveBatch()
      {
         _dispatcher._uncommittedUnitsOfWork.Update(it => it.Remove(UnitOfWork));
         _transaction.Dispose();
      }
   }
}
