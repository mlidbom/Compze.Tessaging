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

namespace Compze.Tessaging.TessageBus._private.GoneTypes;

static class GoneTypesGuardRegistrar
{
   public static IComponentRegistrar GoneTypesGuard(this IComponentRegistrar registrar) => registrar.Register(GoneTypes.GoneTypesGuard.RegisterWith);
}

sealed class GoneTypesGuard
{
   internal static void RegisterWith(IComponentRegistrar registrar) => registrar.Register(
      Singleton.For<GoneTypesGuard>()
               .CreatedBy((ITessagingSqlLayer.IOutboxSqlLayer outbox, ITessagingSqlLayer.IEndpointCatalogSqlLayer catalog, StoredTypes storedTypes, ITypeMap typeMap, TessagingSerializer serializer, EndpointTableSet tables, DeletionSqlDialect dialect, EndpointConfiguration configuration)
                             => new GoneTypesGuard(outbox, catalog, storedTypes, typeMap, serializer, new UnhandledTessagesSql(tables), dialect, configuration)));

   readonly ITessagingSqlLayer.IOutboxSqlLayer _outbox;
   readonly ITessagingSqlLayer.IEndpointCatalogSqlLayer _catalog;
   readonly StoredTypes _storedTypes;
   readonly ITypeMap _typeMap;
   readonly TessagingSerializer _serializer;
   readonly UnhandledTessagesSql _unhandledTessagesSql;
   readonly DeletionSqlDialect _dialect;
   readonly EndpointConfiguration _configuration;

   GoneTypesGuard(ITessagingSqlLayer.IOutboxSqlLayer outbox, ITessagingSqlLayer.IEndpointCatalogSqlLayer catalog, StoredTypes storedTypes, ITypeMap typeMap, TessagingSerializer serializer, UnhandledTessagesSql unhandledTessagesSql, DeletionSqlDialect dialect, EndpointConfiguration configuration)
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

   internal async Task AssertNoPendingTessageTypeIsGoneAsync(IReadOnlyList<ITessagingSqlLayer.UnhandledTessage> unhandled, CancellationToken cancellationToken)
   {
      IReadOnlyList<PendingTessageTypesGoneException.Section> sections = [await DescribeTessagesToSendAsync(cancellationToken).caf(), DescribeTessagesToHandle(unhandled), DescribeTeventsToPublish(unhandled)];
      if(sections.All(it => it.IsEmpty)) return;
      throw new PendingTessageTypesGoneException(_configuration, [..sections.Where(it => !it.IsEmpty)], await _catalog.GetDatabaseDescriptionAsync().caf(), _dialect);
   }

   async Task<PendingTessageTypesGoneException.Section> DescribeTessagesToSendAsync(CancellationToken cancellationToken)
   {
      var undelivered = await _outbox.GetUndeliveredTessagesOfGoneTypesAsync(cancellationToken).caf();
      var endpointNames = undelivered.Counts.Count == 0 ? [] : (await _catalog.GetEntriesAsync().caf()).ToDictionary(it => it.EndpointId, it => it.EndpointName);
      return new PendingTessageTypesGoneException.Section(
         "Tessages to send",
         undelivered.Counts.Select(it => $"{it.Type.Name}: {Format(it.Count)} to the endpoint {endpointNames.GetValueOrDefault(it.ReceiverId) ?? it.ReceiverId.ToString()}{DescribeHeld(it.HeldCount)}"),
         undelivered.DeletionStatements);

      static string DescribeHeld(long heldCount) => heldCount == 0 ? "" : $", of which {Format(heldCount)} held until it is discovered, whether or not it subscribes to them";
   }

   PendingTessageTypesGoneException.Section DescribeTessagesToHandle(IReadOnlyList<ITessagingSqlLayer.UnhandledTessage> unhandled)
   {
      var tessagesByType = unhandled.Where(it => it.Type.IsGone).GroupBy(it => it.Type.GoneType.InternedId, it => it.Type.GoneType).ToList();
      return new PendingTessageTypesGoneException.Section(
         "Received tessages to handle",
         tessagesByType.Select(it => $"{it.First().Name}: {Format(it.Count())}"),
         tessagesByType.Count == 0 ? [] : [_unhandledTessagesSql.DeletionStatementForTypes(tessagesByType.Select(it => it.First()))]);
   }

   PendingTessageTypesGoneException.Section DescribeTeventsToPublish(IReadOnlyList<ITessagingSqlLayer.UnhandledTessage> unhandled)
   {
      var publications = unhandled.Where(it => !it.Type.IsGone && it.Type.StoredType.Type == typeof(ScheduledTeventPublication))
                                  .Select(it => (ScheduledTeventPublication)_serializer.DeserializeTessage(typeof(ScheduledTeventPublication), it.SerializedTessage))
                                  .Where(it => it.IsTeventTypeGone(_typeMap))
                                  .ToList();
      return new PendingTessageTypesGoneException.Section(
         "Scheduled tevents to publish",
         publications.GroupBy(it => it.TeventTypeId).Select(it => $"{DescribeTeventType(it.Key)}: {Format(it.Count())}"),
         _unhandledTessagesSql.DeletionStatementsForIds(publications.Select(it => it.Id)));

      string DescribeTeventType(string typeId) => _storedTypes.FindGoneType(typeId)?.Name ?? $"The type that the earlier version's type mappings map to the ID '{typeId}'";
   }

   static string Format(long count) => count.ToString(CultureInfo.InvariantCulture);
}
