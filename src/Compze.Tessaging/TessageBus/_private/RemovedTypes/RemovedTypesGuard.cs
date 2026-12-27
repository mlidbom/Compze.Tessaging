using System.Globalization;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;
using Compze.Tessaging._private.SqlLayer;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageBus._private.Inbox;
using Compze.Threading.Tasks;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging.TessageBus._private.RemovedTypes;

static class RemovedTypesGuardRegistrar
{
   public static IComponentRegistrar RemovedTypesGuard(this IComponentRegistrar registrar) => registrar.Register(RemovedTypes.RemovedTypesGuard.RegisterWith);
}

sealed class RemovedTypesGuard
{
   internal static void RegisterWith(IComponentRegistrar registrar) => registrar.Register(
      Singleton.For<RemovedTypesGuard>()
               .CreatedBy((ITessagingSqlLayer.IOutboxSqlLayer outbox, ITessagingSqlLayer.IEndpointCatalogSqlLayer catalog, StoredTypes storedTypes, ITypeMap typeMap, TessagingSerializer serializer, EndpointTableSet tables, DeletionSqlDialect dialect, EndpointConfiguration configuration)
                             => new RemovedTypesGuard(outbox, catalog, storedTypes, typeMap, serializer, new UnhandledTessagesSql(tables), dialect, configuration)));

   readonly ITessagingSqlLayer.IOutboxSqlLayer _outbox;
   readonly ITessagingSqlLayer.IEndpointCatalogSqlLayer _catalog;
   readonly StoredTypes _storedTypes;
   readonly ITypeMap _typeMap;
   readonly TessagingSerializer _serializer;
   readonly UnhandledTessagesSql _unhandledTessagesSql;
   readonly DeletionSqlDialect _dialect;
   readonly EndpointConfiguration _configuration;

   RemovedTypesGuard(ITessagingSqlLayer.IOutboxSqlLayer outbox, ITessagingSqlLayer.IEndpointCatalogSqlLayer catalog, StoredTypes storedTypes, ITypeMap typeMap, TessagingSerializer serializer, UnhandledTessagesSql unhandledTessagesSql, DeletionSqlDialect dialect, EndpointConfiguration configuration)
   {
      _outbox = outbox;
      _catalog = catalog;
      _storedTypes = storedTypes;
      _typeMap = typeMap;
      _serializer = serializer;
      _unhandledTessagesSql = unhandledTessagesSql;
      _dialect = dialect;
      _configuration = configuration;
   }

   internal async Task AssertNoPendingTessagesOfRemovedTypesAsync(IReadOnlyList<ITessagingSqlLayer.UnhandledTessage> unhandledTessages, CancellationToken cancellationToken)
   {
      IReadOnlyList<PendingTessageTypesRemovedException.Section> sections = [await DescribeTessagesToSendAsync(cancellationToken).caf(), DescribeTessagesToHandle(unhandledTessages), DescribeTeventsToPublish(unhandledTessages)];
      if(sections.All(it => it.IsEmpty)) return;
      throw new PendingTessageTypesRemovedException(_configuration, [..sections.Where(it => !it.IsEmpty)], await _catalog.GetDatabaseDescriptionAsync().caf(), _dialect);
   }

   async Task<PendingTessageTypesRemovedException.Section> DescribeTessagesToSendAsync(CancellationToken cancellationToken)
   {
      var undelivered = await _outbox.GetUndeliveredTessagesOfRemovedTypesAsync(cancellationToken).caf();
      var endpointNames = undelivered.Counts.Count == 0 ? [] : (await _catalog.GetEntriesAsync().caf()).ToDictionary(it => it.EndpointId, it => it.EndpointName);
      return new PendingTessageTypesRemovedException.Section(
         "Tessages to send",
         undelivered.Counts.Select(it => $"{it.Type.Name}: {Format(it.Count)} to the endpoint {endpointNames.GetValueOrDefault(it.ReceiverId) ?? it.ReceiverId.ToString()}{DescribeHeldCount(it.HeldCount)}"),
         undelivered.DeletionStatements);

      static string DescribeHeldCount(long heldCount) => heldCount == 0 ? "" : $", of which {Format(heldCount)} are held until the endpoint is discovered, whether or not it subscribes to them";
   }

   PendingTessageTypesRemovedException.Section DescribeTessagesToHandle(IReadOnlyList<ITessagingSqlLayer.UnhandledTessage> unhandledTessages)
   {
      var tessagesByType = unhandledTessages.Where(it => it.Type.IsRemoved).GroupBy(it => it.Type.RemovedType.InternedId, it => it.Type.RemovedType).ToList();
      return new PendingTessageTypesRemovedException.Section(
         "Received tessages to handle",
         tessagesByType.Select(it => $"{it.First().Name}: {Format(it.Count())}"),
         tessagesByType.Count == 0 ? [] : [_unhandledTessagesSql.GetDeletionStatementForTypes(tessagesByType.Select(it => it.First()))]);
   }

   PendingTessageTypesRemovedException.Section DescribeTeventsToPublish(IReadOnlyList<ITessagingSqlLayer.UnhandledTessage> unhandledTessages)
   {
      var publications = unhandledTessages.Where(it => !it.Type.IsRemoved && it.Type.StoredType.Type == typeof(ScheduledTeventPublication))
                                  .Select(it => (ScheduledTeventPublication)_serializer.DeserializeTessage(typeof(ScheduledTeventPublication), it.SerializedTessage))
                                  .Where(it => it.IsTeventTypeRemoved(_typeMap))
                                  .ToList();
      return new PendingTessageTypesRemovedException.Section(
         "Scheduled tevents to publish",
         publications.GroupBy(it => it.TeventTypeId).Select(it => $"{DescribeTeventType(it.Key)}: {Format(it.Count())}"),
         _unhandledTessagesSql.GetDeletionStatementsForIds(publications.Select(it => it.Id)));

      string DescribeTeventType(string typeId) => _storedTypes.FindRemovedType(typeId)?.Name ?? $"The type that the earlier version's type mappings map to the ID '{typeId}'";
   }

   static string Format(long count) => count.ToString(CultureInfo.InvariantCulture);
}
