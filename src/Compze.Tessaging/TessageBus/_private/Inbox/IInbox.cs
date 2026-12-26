using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging.Administration._private;

namespace Compze.Tessaging.TessageBus._private.Inbox;

interface IInbox : IInboxAdministration
{
   Task OpenAsync(CancellationToken cancellationToken);

   Task<IReadOnlyList<ITessagingSqlLayer.UnhandledTessage>> GetUnhandledTessagesAsync(CancellationToken cancellationToken);

   void Recover(IReadOnlyList<ITessagingSqlLayer.UnhandledTessage> unhandledTessages);

   void StartHandling();

   Task CloseTommandRunnerAfterWorkEndedAsync();

   Task ReceiveAsync(IReadOnlyList<TransportTessage.Incoming> tessages);

   Task AdmitSelfSentTommandAsync(IAtLeastOnceTommand tommand, CancellationToken cancellationToken);

   void AdmitSelfSentTommand(IAtLeastOnceTommand tommand);

   Task CloseSelfSendAdmissionAsync(Action<IReadOnlyList<string>> reportPendingUnitsOfWork);

   Task DrainAndStopHandlingAsync(CancellationToken cancellationToken);

   ///<summary>Stops handling tommands with non-transactional handlers at once, and everything else when the token is cancelled.</summary>
   CancellationTokenRegistration RegisterHandlingStopOnCancellation(CancellationToken cancellationToken);
}
