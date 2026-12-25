using Compze.Internals.Contracts;
using Tessage = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.InboxTessageDatabaseSchemaStrings;

namespace Compze.Tessaging._internal.SqlLayer;

sealed class FailedTessagesCursor
{
   internal static FailedTessagesCursor First { get; } = new(null, 0);

   internal static FailedTessagesCursor StartAtMarkedTime(DateTime markedFailedUtc)
   {
      Argument.Assert(markedFailedUtc.Kind == DateTimeKind.Utc);
      var storedPrecision = markedFailedUtc.TruncateToMicroseconds();
      return new(storedPrecision, markedFailedUtc == storedPrecision ? 0 : long.MaxValue);
   }

   internal static FailedTessagesCursor StartAfter(ITessagingSqlLayer.FailedTessage lastTessage) => new(lastTessage.MarkedFailedUtc, lastTessage.GeneratedId);

   FailedTessagesCursor(DateTime? markedFromUtc, long afterGeneratedId)
   {
      MarkedFromUtc = markedFromUtc;
      AfterGeneratedId = afterGeneratedId;
   }

   internal DateTime? MarkedFromUtc { get; }
   internal long AfterGeneratedId { get; }

   internal string SqlCondition => MarkedFromUtc == null ? "" :
      $"AND {Tessage.MarkedFailedUtc} >= @MarkedFromUtc AND ({Tessage.MarkedFailedUtc} > @MarkedFromUtc OR {Tessage.GeneratedId} > @AfterGeneratedId)";
}
