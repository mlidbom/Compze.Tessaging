using System.Data.Common;
using System.Globalization;
using Compze.DbPool;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;

namespace Compze.Tests.Infrastructure.Sql;

public static class ServerDatabaseLockWaits
{
   static readonly TimeSpan PollingInterval = TimeSpan.FromMilliseconds(20);

   extension(IReservedDatabase @this)
   {
      public async Task AwaitLockWaitersAsync(int sessions, TimeSpan timeout)
      {
         await using var control = await @this.OpenIndependentSessionAsync().ConfigureAwait(false);
         await using var count = control.CreateCommand();
         count.CommandText = GetLockWaiterCountSql(control);
         using var deadline = new CancellationTokenSource(timeout);
         var waiterCount = 0;
         try
         {
            while((waiterCount = Convert.ToInt32(await count.ExecuteScalarAsync(deadline.Token).ConfigureAwait(false), CultureInfo.InvariantCulture)) < sessions)
               await Task.Delay(PollingInterval, deadline.Token).ConfigureAwait(false);
         }
         catch(OperationCanceledException) when(deadline.IsCancellationRequested)
         {
            throw new TimeoutException($"After {timeout}, the database server showed {waiterCount} sessions on the database waiting for a lock, not {sessions}.");
         }
      }
   }

   static string GetLockWaiterCountSql(DbConnection control) => control switch
   {
      SqlConnection => "SELECT COUNT(*) FROM sys.dm_exec_requests WHERE database_id = DB_ID() AND wait_type LIKE 'LCK[_]M[_]%'",
      NpgsqlConnection => "SELECT COUNT(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'",
      MySqlConnection => """
                         SELECT COUNT(DISTINCT waits.REQUESTING_ENGINE_TRANSACTION_ID)
                         FROM performance_schema.data_lock_waits waits
                         JOIN performance_schema.data_locks requested ON requested.ENGINE_LOCK_ID = waits.REQUESTING_ENGINE_LOCK_ID
                         WHERE requested.OBJECT_SCHEMA = DATABASE()
                         """,
      _ => throw new InvalidOperationException($"{control.GetType()} is no connection to a database server.")
   };
}
