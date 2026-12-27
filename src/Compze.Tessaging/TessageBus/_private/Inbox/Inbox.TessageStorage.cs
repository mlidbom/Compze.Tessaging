using Compze.Tessaging._private.EndpointCatalog;
using Compze.Internals.TransactionsBX;
using Compze.Internals.Contracts;
using Compze.Tessaging.Administration;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.TessageBus._private.Inbox;

class InboxTessageStorage(ITessagingSqlLayer.IInboxSqlLayer sqlLayer, EndpointId endpointId, InboxClock clock, EndpointProcessLock processLock) : Inbox.ITessageStorage
{
   readonly ITessagingSqlLayer.IInboxSqlLayer _sqlLayer = sqlLayer;
   readonly EndpointProcessLock _processLock = processLock;
   readonly InboxClock _clock = clock;
   readonly EndpointId _endpointId = endpointId;
   volatile bool _isCatalogInitializedUnderInboxLock;

   public Task<InboxBatch.Admission> SaveIncomingTessagesAsync(IReadOnlyList<TransportTessage.Incoming> tessages) =>
      _sqlLayer.AdmitAsync(new InboxBatch([..tessages.Select(it => (it.TessageId, it.TessageTypeId, it.Body, it.DeliveryStreamPosition._assert().NotNull()))]));

   public void SaveSelfSentTessage(TransportTessage.Incoming tessage)
      => _sqlLayer.SaveSelfSentTessage(tessage.TessageId, tessage.TessageTypeId, tessage.Body, _endpointId);

   public async Task SaveSelfSentTessageAsync(TransportTessage.Incoming tessage)
      => await _sqlLayer.SaveSelfSentTessageAsync(tessage.TessageId, tessage.TessageTypeId, tessage.Body, _endpointId, CancellationToken.None).caf();

   public async Task<bool> TryClaimForHandlingAsync(TransportTessage.Incoming tessage, CancellationToken cancellationToken)
      => await _sqlLayer.TryClaimForHandlingAsync(tessage.TessageId, cancellationToken).caf();

   public async Task<IReadOnlyList<ITessagingSqlLayer.UnhandledTessage>> GetUnhandledTessagesAsync(CancellationToken cancellationToken)
      => await _sqlLayer.GetUnhandledTessagesAsync(cancellationToken).caf();

   public async Task DeleteHandledAsync(TransportTessage.Incoming tessage, CancellationToken cancellationToken)
      => (await _sqlLayer.DeleteHandledAsync(tessage.TessageId, cancellationToken).caf())
               ._assert(affectedRows => affectedRows == 1);

   //The commit is attempted only after the database has acknowledged the update, which locks the row. So if it is uncertain
   //whether the commit succeeded, the recovery scan of the next start waits until this write has been committed or rolled back.
   public async Task<bool> TryRecordFailedHandlingAttemptAsync(TransportTessage.Incoming tessage, HandlingFailure failure, TimeSpan failingDuration, CancellationToken cancellationToken) =>
      (await ExecuteInCancellableTransactionAsync(() => _sqlLayer.RecordFailedHandlingAttemptAsync(tessage.TessageId, failure.StackTrace, failure.Message, failure.ExceptionType, failingDuration, cancellationToken), cancellationToken).caf()) == 1;

   public async Task<DateTime> MarkAsFailedAsync(TransportTessage.Incoming tessage, CancellationToken cancellationToken)
   {
      //Whole microseconds are the finest resolution every SQL layer can persist and read back.
      var markedFailedUtc = _clock.UtcNowWithStoragePrecision;
      (await ExecuteInCancellableTransactionAsync(() => _sqlLayer.MarkAsFailedAsync(tessage.TessageId, tessage.TessageTypeId, tessage.WrappedTeventTypeId, markedFailedUtc, cancellationToken), cancellationToken).caf())
         ._assert(affectedRows => affectedRows == 1);
      return markedFailedUtc;
   }

   public async Task<IReadOnlyList<ITessagingSqlLayer.FailedTessage>> GetFailedTessagesAsync(FailedTessagesQuery query, CancellationToken cancellationToken)
   {
      if(query.TessageType != null && (!_isCatalogInitializedUnderInboxLock || !_processLock.IsHeld)) await _sqlLayer.InitAsync(includeUnhandledTessageTypes: false).caf();
      return await _sqlLayer.GetFailedTessagesAsync(query, cancellationToken).caf();
   }

   public async Task<ITessagingSqlLayer.UnhandledTessage?> TryMarkForRetryAsync(TessageId tessageId, CancellationToken cancellationToken)
      => await ExecuteInCancellableTransactionAsync(() => _sqlLayer.TryMarkForRetryAsync(tessageId, cancellationToken), cancellationToken).caf();

   //Check cancellation before voting to commit. Once the write commits, its caller must finish the corresponding ready queue update.
   static Task<TResult> ExecuteInCancellableTransactionAsync<TResult>(Func<Task<TResult>> write, CancellationToken cancellationToken) =>
      TransactionScopeBX.ExecuteAsync(async () =>
      {
         var result = await write().caf();
         cancellationToken.ThrowIfCancellationRequested();
         return result;
      });

   public async Task StartAsync()
   {
      await _sqlLayer.InitAsync().caf();
      await _sqlLayer.OpenSelfSendStreamAsync(_endpointId).caf();
      _isCatalogInitializedUnderInboxLock = true;
   }
}
