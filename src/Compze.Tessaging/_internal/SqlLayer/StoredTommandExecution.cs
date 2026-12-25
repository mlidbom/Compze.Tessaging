using System.Data.Common;
using Compze.Tessaging.TessageBus._internal.AtLeastOnce;
using Runner = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.TommandRunnerOwnershipSchemaStrings;
using Inbox = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.InboxTessageDatabaseSchemaStrings;

namespace Compze.Tessaging._internal.SqlLayer;

static class StoredTommandExecution
{
   internal const string RunnerOwnershipColumns = $"{Runner.StoreId}, {Runner.LockDomainId}, {Runner.Generation}, {Runner.Location}, {Runner.MachineId}";

   internal const string AttemptColumns = $"{Inbox.AttemptNumber}, {Inbox.AttemptGeneration}, {Inbox.AttemptPhase}, {Inbox.ExceptionCount}, {Inbox.FailingDurationMilliseconds}, " +
                                          $"{Inbox.RetryDueUtc}, {Inbox.LastFailureUtc}, {Inbox.LastFailureWasTimeout}, {Inbox.ExceptionType}, {Inbox.ExceptionMessage}, {Inbox.ExceptionStackTrace}";

   internal const string AttemptAssignments = $"{Inbox.AttemptNumber} = @{Inbox.AttemptNumber}, {Inbox.AttemptGeneration} = @{Inbox.AttemptGeneration}, " +
                                              $"{Inbox.AttemptPhase} = @{Inbox.AttemptPhase}, {Inbox.ExceptionCount} = @{Inbox.ExceptionCount}, " +
                                              $"{Inbox.FailingDurationMilliseconds} = @{Inbox.FailingDurationMilliseconds}, {Inbox.RetryDueUtc} = @{Inbox.RetryDueUtc}, " +
                                              $"{Inbox.LastFailureUtc} = @{Inbox.LastFailureUtc}, {Inbox.LastFailureWasTimeout} = @{Inbox.LastFailureWasTimeout}, " +
                                              $"{Inbox.ExceptionType} = @{Inbox.ExceptionType}, {Inbox.ExceptionMessage} = @{Inbox.ExceptionMessage}, " +
                                              $"{Inbox.ExceptionStackTrace} = @{Inbox.ExceptionStackTrace}";

   internal static TommandRunnerOwnershipState ReadRunnerOwnership(DbDataReader reader) =>
      new(storeId: reader.GetGuid(0),
          lockDomainId: GuidOrNull(reader, 1),
          generation: GuidOrNull(reader, 2),
          location: StringOrNull(reader, 3),
          machineId: StringOrNull(reader, 4));

   internal static AttemptState? ReadAttempt(DbDataReader reader) =>
      reader.IsDBNull(0)
         ? null
         : new AttemptState(number: reader.GetInt32(0),
                            generation: reader.GetGuid(1),
                            phase: (Phase)reader.GetInt16(2),
                            failedHandlingAttempts: reader.GetInt32(3),
                            failingDuration: TimeSpan.FromMilliseconds(reader.GetInt64(4)),
                            retryDueUtc: UtcOrNull(reader, 5),
                            lastFailureUtc: UtcOrNull(reader, 6),
                            lastFailureWasTimeout: reader.GetBoolean(7),
                            exceptionType: StringOrNull(reader, 8),
                            message: StringOrNull(reader, 9),
                            stackTrace: StringOrNull(reader, 10));

   static Guid? GuidOrNull(DbDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetGuid(column);
   static string? StringOrNull(DbDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetString(column);
   static DateTime? UtcOrNull(DbDataReader reader, int column) => reader.IsDBNull(column) ? null : DateTime.SpecifyKind(reader.GetDateTime(column), DateTimeKind.Utc);
}
