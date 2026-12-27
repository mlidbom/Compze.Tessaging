using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;

sealed class UndeliveredTessagesOfRemovedTypes
{
   internal static readonly UndeliveredTessagesOfRemovedTypes None = new([], []);

   internal static UndeliveredTessagesOfRemovedTypes Create(IReadOnlyList<RemovedType> removedTypes, IReadOnlyList<(int InternedTypeId, EndpointId ReceiverId, long Count, long HeldCount)> counts, UndeliveredTessagesOfRemovedTypesSql sql)
   {
      var undeliveredTypes = removedTypes.Where(type => counts.Any(it => it.InternedTypeId == type.InternedId)).ToList();
      if(undeliveredTypes.Count == 0) return None;
      return new UndeliveredTessagesOfRemovedTypes([..counts.Select(it => (undeliveredTypes.Single(type => type.InternedId == it.InternedTypeId), it.ReceiverId, it.Count, it.HeldCount))],
                                                sql.GetDeletionStatements(undeliveredTypes, hasHeldTevents: counts.Any(it => it.HeldCount > 0)));
   }

   UndeliveredTessagesOfRemovedTypes(IReadOnlyList<(RemovedType Type, EndpointId ReceiverId, long Count, long HeldCount)> counts, IReadOnlyList<string> deletionStatements)
   {
      Counts = counts;
      DeletionStatements = deletionStatements;
   }

   internal IReadOnlyList<(RemovedType Type, EndpointId ReceiverId, long Count, long HeldCount)> Counts { get; }

   internal IReadOnlyList<string> DeletionStatements { get; }
}
