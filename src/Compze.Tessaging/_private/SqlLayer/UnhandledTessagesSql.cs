using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;
using Tessage = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.InboxTessageDatabaseSchemaStrings;

namespace Compze.Tessaging._private.SqlLayer;

sealed class UnhandledTessagesSql(EndpointTableSet tables)
{
   const int MaxIdsPerStatement = 1000;

   readonly EndpointTableSet _tables = tables;

   internal string DeletionStatementForTypes(IEnumerable<GoneType> types) => DeletionStatement($"{Tessage.TypeId} IN ({GoneType.SqlListOfInternedIds(types)})");

   internal IReadOnlyList<string> DeletionStatementsForIds(IEnumerable<TessageId> ids) =>
      [..ids.Chunk(MaxIdsPerStatement).Select(chunk => DeletionStatement($"{Tessage.TessageId} IN ({string.Join(", ", chunk.Select(it => $"'{it.Value:D}'"))})"))];

   string DeletionStatement(string condition) => $"DELETE FROM {_tables.InboxTessages} WHERE {Tessage.Status} = {(int)InboxTessageStatus.UnHandled} AND {condition};";
}
