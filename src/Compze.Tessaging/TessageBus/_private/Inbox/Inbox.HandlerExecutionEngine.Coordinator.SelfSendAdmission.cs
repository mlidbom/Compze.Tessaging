using System.Transactions;
using Compze.Internals.Contracts;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.TessageBus._private.Inbox;

partial class Inbox
{
   partial class HandlerExecutionEngine
   {
      partial class Coordinator
      {
         internal class SelfSendAdmission
         {
            //todo: A sender holds the admission row's lock through its commit, so units of work that send to the endpoint itself
            //   commit one at a time: the limit Outbox.Numbering lifted for the outbox. The same lift is outlined: a tommand takes its
            //   place in the handling order as its row is written, with no lock in the database, since the handling order already
            //   waits for each place's sender to commit or roll back. It would change the inbox's UnitOfWorkBatch, this class,
            //   each engine's SaveSelfSentTessage and the inbox schema's numbers for the endpoint's own rows.
            readonly Coordinator _coordinator;
            HandlerExecutionTask? _pendingExecution;
            bool _hasEnded;
            bool _senderCommitted;

            internal string TessageDescription { get; }

            internal SelfSendAdmission(Coordinator coordinator, string tessageDescription)
            {
               _coordinator = coordinator;
               TessageDescription = tessageDescription;
            }

            internal void EnqueuePendingSenderCommit(TransportTessage.Incoming tessage)
            {
               //Resolve the partition outside the lock. Deserialization and the partitioner can run consumer code.
               var execution = _coordinator.CreateHandlerExecutionTask(tessage, sender: _coordinator._endpointId, HandlingFailureHistory.None);
               _coordinator._implementation.Update(implementation =>
               {
                  State.Assert(!_senderCommitted, $"The transaction that sent tessage {tessage.TessageId} to the endpoint itself committed before the send had ended: a send must be awaited before its unit of work ends.");
                  //The sender's transaction ended without committing, for example because it timed out, and the tessage's row was
                  //rolled back with it.
                  if(_hasEnded) return;
                  if(!implementation.CanEnqueueSelfSends) return;
                  _pendingExecution = execution;
                  implementation.EnqueuePendingSenderCommit(_pendingExecution);
               });
            }

            internal void RegisterTransactionCompletion(Transaction senderTransaction)
            {
               try
               {
                  senderTransaction.TransactionCompleted += (_, completion) =>
                  {
                     if(completion.Transaction._assert().NotNull().TransactionInformation.Status == TransactionStatus.Committed) OnSenderCommitted();
                     else OnSenderNotCommitted();
                  };
               }
               catch
               {
                  OnSenderNotCommitted();
                  throw;
               }
            }

            void OnSenderCommitted() => _coordinator._implementation.Update(implementation =>
            {
               _hasEnded = true;
               _senderCommitted = true;
               implementation.OnSelfSendCommitted(this, _pendingExecution);
            });

            void OnSenderNotCommitted() => _coordinator._implementation.Update(implementation =>
            {
               _hasEnded = true;
               implementation.OnSelfSendWithdrawn(this, _pendingExecution);
            });
         }
      }
   }
}
