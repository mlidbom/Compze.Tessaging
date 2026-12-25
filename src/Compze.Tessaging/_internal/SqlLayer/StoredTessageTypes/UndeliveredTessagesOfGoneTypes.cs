using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;

sealed class UndeliveredTessagesOfGoneTypes
{
   internal static readonly UndeliveredTessagesOfGoneTypes None = new([], []);

   internal static UndeliveredTessagesOfGoneTypes Create(IReadOnlyList<GoneType> goneTypes, IReadOnlyList<(int InternedTypeId, EndpointId ReceiverId, long Count, long HeldCount)> counts, UndeliveredTessagesOfGoneTypesSql sql)
   {
      var undeliveredTypes = goneTypes.Where(type => counts.Any(it => it.InternedTypeId == type.InternedId)).ToList();
      if(undeliveredTypes.Count == 0) return None;
      return new UndeliveredTessagesOfGoneTypes([..counts.Select(it => (undeliveredTypes.Single(type => type.InternedId == it.InternedTypeId), it.ReceiverId, it.Count, it.HeldCount))],
                                                sql.DeletionStatements(undeliveredTypes, anyIsHeld: counts.Any(it => it.HeldCount > 0)));
   }

   UndeliveredTessagesOfGoneTypes(IReadOnlyList<(GoneType Type, EndpointId ReceiverId, long Count, long HeldCount)> counts, IReadOnlyList<string> deletionStatements)
   {
      Counts = counts;
      DeletionStatements = deletionStatements;
   }

   internal IReadOnlyList<(GoneType Type, EndpointId ReceiverId, long Count, long HeldCount)> Counts { get; }

   internal IReadOnlyList<string> DeletionStatements { get; }
}
