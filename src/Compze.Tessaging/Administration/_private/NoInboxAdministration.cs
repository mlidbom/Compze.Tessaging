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

   //The administration API never calls this. The tommand that retries a tessage comes from the endpoint that listed the tessage
   //as marked failed, and every other endpoint rejects it.
   public Task RetryAsync(TessageId tessageId, CancellationToken cancellationToken) =>
      throw new InvalidOperationException($"Tessage {tessageId} cannot be retried on a best-effort endpoint. Such an endpoint has no inbox, and so no failed tessages.");
}
