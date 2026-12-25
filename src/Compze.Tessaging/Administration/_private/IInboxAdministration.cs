using Compze.Tessaging._internal.SqlLayer;

namespace Compze.Tessaging.Administration._private;

interface IInboxAdministration
{
   Task<IReadOnlyList<ITessagingSqlLayer.FailedTessage>> GetFailedTessagesAsync(FailedTessagesQuery query, CancellationToken cancellationToken);

   Task RetryAsync(TessageId tessageId, CancellationToken cancellationToken);
}
