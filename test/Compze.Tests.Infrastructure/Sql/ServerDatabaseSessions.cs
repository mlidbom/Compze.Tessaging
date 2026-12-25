using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using Compze.DbPool;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;

namespace Compze.Tests.Infrastructure.Sql;

public static class ServerDatabaseSessions
{
   static readonly TimeSpan SessionTerminationTimeout = TimeSpan.FromSeconds(30);

   const string ProcessLockApplicationName = "Compze process locks";

   public static void EndOtherSessions(IReservedDatabase database) => EndSessions(database, (server, control) => server.GetOtherSessions(control));

   public static void EndProcessLockSessions(IReservedDatabase database) =>
      EndSessions(database, (server, control) => server.GetProcessLockSessions(control));

   public static void EndSession(IReservedDatabase database, DbConnection fixtureConnection) =>
      EndSessions(database, (server, control) =>
      {
         if(fixtureConnection.GetType() != control.GetType() || fixtureConnection.DataSource != control.DataSource || fixtureConnection.Database != control.Database)
            throw new InvalidOperationException("The captured connection belongs to another database.");
         var id = fixtureConnection switch
         {
            SqlConnection sqlServer => sqlServer.ServerProcessId,
            NpgsqlConnection postgreSql => postgreSql.ProcessID,
            MySqlConnection mySql => mySql.ServerThread,
            _ => throw new InvalidOperationException($"Unknown database driver {fixtureConnection.GetType()}.")
         };
         return [server.GetOtherSessions(control).Single(session => session == id)];
      });

   static void EndSessions(IReservedDatabase database, Func<ServerSessions, DbConnection, IReadOnlyList<long>> getSessionsToEnd)
   {
      using var control = database.OpenIndependentSession();
      var server = ServerSessions.Create(control);
      var sessionsToEnd = getSessionsToEnd(server, control);
      foreach(var session in sessionsToEnd) server.End(control, session);

      var stopwatch = Stopwatch.StartNew();
      while(server.GetOtherSessions(control).Intersect(sessionsToEnd).Any())
      {
         if(stopwatch.Elapsed > SessionTerminationTimeout) throw new InvalidOperationException($"The database server did not end the sessions on the database within {SessionTerminationTimeout}.");
         Thread.Sleep(20);
      }
   }

   abstract class ServerSessions
   {
      protected abstract string SelectOtherSessionsSql { get; }

      protected abstract string SelectProcessLockSessionsSql { get; }

      protected abstract string GetEndSessionSql(long session);

      protected abstract bool IsSessionAlreadyClosed(DbException failure);

      internal IReadOnlyList<long> GetOtherSessions(DbConnection control) => GetSessions(control, SelectOtherSessionsSql);

      internal IReadOnlyList<long> GetProcessLockSessions(DbConnection control) => GetSessions(control, SelectProcessLockSessionsSql);

      static IReadOnlyList<long> GetSessions(DbConnection control, string sql)
      {
         using var command = control.CreateCommand();
         command.CommandText = sql;
         using var reader = command.ExecuteReader();
         var sessions = new List<long>();
         while(reader.Read()) sessions.Add(Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture));
         return sessions;
      }

      internal void End(DbConnection control, long session)
      {
         using var command = control.CreateCommand();
         command.CommandText = GetEndSessionSql(session);
         try
         {
            command.ExecuteNonQuery();
         }
         catch(DbException failure) when(IsSessionAlreadyClosed(failure)) {} //A session that ended between the listing and its end is ended.
      }

      internal static ServerSessions Create(DbConnection control) => control switch
      {
         SqlConnection => new SqlServer(),
         NpgsqlConnection => new PostgreSql(),
         MySqlConnection => new MySql(),
         _ => throw new InvalidOperationException($"{control.GetType()} is no connection to a database server.")
      };
   }

   sealed class SqlServer : ServerSessions
   {
      const int InactiveProcessIdError = 6106;
      protected override string SelectOtherSessionsSql => "SELECT session_id FROM sys.dm_exec_sessions WHERE database_id = DB_ID() AND is_user_process = 1 AND session_id <> @@SPID";
      protected override string SelectProcessLockSessionsSql => $"{SelectOtherSessionsSql} AND program_name = '{ProcessLockApplicationName}'";
      protected override string GetEndSessionSql(long session) => $"KILL {session}";
      protected override bool IsSessionAlreadyClosed(DbException failure) => failure is SqlException { Number: InactiveProcessIdError };
   }

   sealed class PostgreSql : ServerSessions
   {
      protected override string SelectOtherSessionsSql => "SELECT pid FROM pg_stat_activity WHERE datname = current_database() AND backend_type = 'client backend' AND pid <> pg_backend_pid()";
      protected override string SelectProcessLockSessionsSql => $"{SelectOtherSessionsSql} AND application_name = '{ProcessLockApplicationName}'";
      protected override string GetEndSessionSql(long session) => $"SELECT pg_terminate_backend({session})";
      protected override bool IsSessionAlreadyClosed(DbException failure) => false;
   }

   sealed class MySql : ServerSessions
   {
      protected override string SelectOtherSessionsSql => "SELECT id FROM information_schema.processlist WHERE db = DATABASE() AND id <> CONNECTION_ID()";

      protected override string SelectProcessLockSessionsSql =>
         $"{SelectOtherSessionsSql} AND id IN (SELECT PROCESSLIST_ID FROM performance_schema.session_account_connect_attrs WHERE ATTR_NAME = 'program_name' AND ATTR_VALUE = '{ProcessLockApplicationName}')";
      protected override string GetEndSessionSql(long session) => $"KILL CONNECTION {session}";
      protected override bool IsSessionAlreadyClosed(DbException failure) => failure is MySqlException { ErrorCode: MySqlErrorCode.NoSuchThread };
   }
}
