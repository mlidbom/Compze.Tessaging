using Compze.Tessaging.TessageBus._internal.AtLeastOnce;

namespace Compze.Tessaging._internal.SqlLayer;

interface ITommandExecutionSqlLayer
{
   Task<TommandRunnerOwnershipState?> LockAndReadRunnerOwnershipAsync(bool forUpdate, CancellationToken cancellationToken);
   Task WriteRunnerOwnershipAsync(TommandRunnerOwnershipState ownership, bool creating, CancellationToken cancellationToken);
   Task<AttemptState?> ReadAttemptAsync(TessageId id, CancellationToken cancellationToken);

   Task WriteAttemptAsync(TessageId id, AttemptState attempt, CancellationToken cancellationToken);
}
