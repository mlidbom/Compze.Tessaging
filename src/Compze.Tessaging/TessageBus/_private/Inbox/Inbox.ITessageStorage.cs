using Compze.Tessaging.Administration;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.TessageBus._private.Inbox;

partial class Inbox
{
   internal interface ITessageStorage
   {
      Task<InboxBatch.Admission> SaveIncomingTessagesAsync(IReadOnlyList<TransportTessage.Incoming> tessages);

      void SaveSelfSentTessage(TransportTessage.Incoming tessage);

      Task SaveSelfSentTessageAsync(TransportTessage.Incoming tessage);

      Task<bool> TryClaimForHandlingAsync(TransportTessage.Incoming tessage, CancellationToken cancellationToken);

      Task<IReadOnlyList<ITessagingSqlLayer.UnhandledTessage>> GetUnhandledTessagesAsync(CancellationToken cancellationToken);

      Task DeleteHandledAsync(TransportTessage.Incoming tessage, CancellationToken cancellationToken);

      Task<bool> TryRecordFailedHandlingAttemptAsync(TransportTessage.Incoming tessage, HandlingFailure failure, TimeSpan failingDuration, CancellationToken cancellationToken);

      Task<DateTime> MarkAsFailedAsync(TransportTessage.Incoming tessage, CancellationToken cancellationToken);

      Task<IReadOnlyList<ITessagingSqlLayer.FailedTessage>> GetFailedTessagesAsync(FailedTessagesQuery query, CancellationToken cancellationToken);

      Task<ITessagingSqlLayer.UnhandledTessage?> TryMarkForRetryAsync(TessageId tessageId, CancellationToken cancellationToken);

      Task StartAsync();
   }
}
