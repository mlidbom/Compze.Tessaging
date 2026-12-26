using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging._internal.SqlLayer;

namespace Compze.Tessaging.Administration._private;

class NoInboxAdministration : IInboxAdministration
{
   internal static void RegisterWith(IComponentRegistrar registrar) =>
      registrar.Register(Singleton.For<IInboxAdministration>().CreatedBy(() => new NoInboxAdministration()));

   public Task<IReadOnlyList<ITessagingSqlLayer.FailedTessage>> GetFailedTessagesAsync(FailedTessagesQuery query, CancellationToken cancellationToken) =>
      Task.FromResult<IReadOnlyList<ITessagingSqlLayer.FailedTessage>>([]);

   //Unreachable through the administration API: a retry form is taken from a tessage the endpoint listed as marked failed, and
   //is rejected by any other endpoint.
   public Task RetryAsync(TessageId tessageId, CancellationToken cancellationToken) =>
      throw new InvalidOperationException($"Tessage {tessageId} cannot be retried on a best-effort endpoint. Such an endpoint has no inbox, and so no failed tessages.");
}
