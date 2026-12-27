using Compze.DbPool;
using Compze.DbPool.MySql;
using System.Data.Common;
using MySqlConnector;

namespace Compze.Tests.Infrastructure.Sql;

public sealed partial class ServerDatabaseCommandBlocker
{
   sealed class MySql(MySqlConnection holder) : ServerLock
   {
      internal static async Task<ServerLock> OpenAsync(IReservedDatabase<MySqlConnection> database) =>
         new MySql(await database.WithConnectionSettings(it =>
                                 {
                                    it.Pooling = false;
                                    it.AutoEnlist = false;
                                    it.AllowUserVariables = true;
                                 })
                                 .OpenConnectionAsync().ConfigureAwait(false));

      internal override MySqlConnection Holder { get; } = holder;

      readonly string _lock = "compze-spec-" + Guid.NewGuid().ToString("N");
      internal override int GetSessionId(DbConnection connection) => ((MySqlConnection)connection).ServerThread;
      internal override string TakeLockSql => $"SELECT GET_LOCK('{_lock}', 0)";

      //If the blocker is released before the command is cancelled, the command gets the lock. This then releases it again. DO
      //returns no result set.
      internal override string WaitForLockSql => $"DO RELEASE_LOCK(IF(GET_LOCK('{_lock}', -1) = 1, '{_lock}', NULL)); ";

      string SelectBlockedSession(int waiter) =>
         $"SELECT id FROM information_schema.processlist WHERE id = {waiter} AND state = 'User lock' AND LOCATE('{_lock}', info) > 0 AND IS_USED_LOCK('{_lock}') = CONNECTION_ID()";
      internal override string GetBlockedSessionCountSql(int waiter) => $"SELECT COUNT(*) FROM ({SelectBlockedSession(waiter)}) AS blocked";

      internal override async Task DisconnectAsync(int waiter)
      {
         //KILL requires a session id and doesn't permit a subquery. So the holder's own session first selects the session that is
         //proven to wait for the lock. If there is none, the value is NULL, and no other session can be disconnected.
         await ScalarAsync(Holder, $"SET @compze_waiter = ({SelectBlockedSession(waiter)}); KILL CONNECTION @compze_waiter;").ConfigureAwait(false);
      }
   }
}
