using System.Data.Common;
using System.Globalization;
using Compze.Tessaging.Endpoints;
using Dispatching = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.OutboxTessageDispatchingTableSchemaStrings;
using Held = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.OutboxHeldTeventsSchemaStrings;
using Tessage = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.OutboxTessagesDatabaseSchemaStrings;

namespace Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;

sealed class UndeliveredTessagesOfRemovedTypesSql(EndpointTableSet tables, DeletionSqlDialect dialect)
{
   readonly EndpointTableSet _tables = tables;
   readonly string _falseLiteral = dialect.FalseLiteral;

   internal string InternedTypeIdsQuery => $"SELECT DISTINCT {Tessage.TypeId} FROM {_tables.OutboxTessages}";

   internal string GetUndeliveredTessageCountsQuery(IReadOnlyList<RemovedType> removedTypes) =>
      $"""
       SELECT t.{Tessage.TypeId}, d.{Dispatching.EndpointId}, COUNT(*), COUNT(h.{Held.TessageId})
       FROM {_tables.OutboxTessages} t
       INNER JOIN {_tables.OutboxTessageDispatching} d ON d.{Dispatching.TessageId} = t.{Tessage.TessageId}
       LEFT JOIN {_tables.OutboxHeldTevents} h ON h.{Held.EndpointId} = d.{Dispatching.EndpointId} AND h.{Held.TessageId} = d.{Dispatching.TessageId}
       WHERE t.{Tessage.TypeId} IN ({RemovedType.FormatInternedIdsAsSqlList(removedTypes)})
         AND d.{Dispatching.IsReceived} = {_falseLiteral}
         AND d.{Dispatching.IsStranded} = {_falseLiteral}
       GROUP BY t.{Tessage.TypeId}, d.{Dispatching.EndpointId}
       """;

   internal static (int InternedTypeId, EndpointId ReceiverId, long Count, long HeldCount) ReadUndeliveredTessageCount(DbDataReader reader) =>
      (reader.GetInt32(0), new EndpointId(reader.GetGuid(1)), ReadCount(reader, 2), ReadCount(reader, 3));

   static long ReadCount(DbDataReader reader, int column) => Convert.ToInt64(reader.GetValue(column), CultureInfo.InvariantCulture);

   internal IReadOnlyList<string> GetDeletionStatements(IReadOnlyList<RemovedType> removedTypes, bool hasHeldTevents)
   {
      var internedTypeIds = RemovedType.FormatInternedIdsAsSqlList(removedTypes);
      var tessageIds = $"SELECT {Tessage.TessageId} FROM {_tables.OutboxTessages} WHERE {Tessage.TypeId} IN ({internedTypeIds})";
      string[] heldTeventMarkDeletions = hasHeldTevents ? [$"DELETE FROM {_tables.OutboxHeldTevents} WHERE {Held.TessageId} IN ({tessageIds});"] : [];
      return
      [
         ..heldTeventMarkDeletions,
         $"DELETE FROM {_tables.OutboxTessageDispatching} WHERE {Dispatching.IsReceived} = {_falseLiteral} AND {Dispatching.IsStranded} = {_falseLiteral} "
       + $"AND {Dispatching.TessageId} IN ({tessageIds});",
         $"DELETE FROM {_tables.OutboxTessages} WHERE {Tessage.TypeId} IN ({internedTypeIds}) "
       + $"AND NOT EXISTS (SELECT 1 FROM {_tables.OutboxTessageDispatching} d WHERE d.{Dispatching.TessageId} = {_tables.OutboxTessages}.{Tessage.TessageId});"
      ];
   }
}
