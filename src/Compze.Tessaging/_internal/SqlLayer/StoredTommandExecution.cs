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
          lockDomainId: GetNullableGuid(reader, 1),
          generation: GetNullableGuid(reader, 2),
          location: GetNullableString(reader, 3),
          machineId: GetNullableString(reader, 4));

   internal static AttemptState? ReadAttempt(DbDataReader reader) =>
      reader.IsDBNull(0)
         ? null
         : new AttemptState(number: reader.GetInt32(0),
                            generation: reader.GetGuid(1),
                            phase: (Phase)reader.GetInt16(2),
                            failedHandlingAttempts: reader.GetInt32(3),
                            failingDuration: TimeSpan.FromMilliseconds(reader.GetInt64(4)),
                            retryDueUtc: GetNullableUtcDateTime(reader, 5),
                            lastFailureUtc: GetNullableUtcDateTime(reader, 6),
                            lastFailureWasTimeout: reader.GetBoolean(7),
                            exceptionType: GetNullableString(reader, 8),
                            message: GetNullableString(reader, 9),
                            stackTrace: GetNullableString(reader, 10));

   static Guid? GetNullableGuid(DbDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetGuid(column);
   static string? GetNullableString(DbDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetString(column);
   static DateTime? GetNullableUtcDateTime(DbDataReader reader, int column) => reader.IsDBNull(column) ? null : DateTime.SpecifyKind(reader.GetDateTime(column), DateTimeKind.Utc);
}
