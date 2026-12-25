using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using Compze.DbPool;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;

namespace Compze.Tests.Infrastructure.Sql;

public sealed partial class ServerDatabaseCommandBlocker : IAsyncDisposable, IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>
{
   readonly ServerLock _lock;
   readonly Func<string, bool> _matches;
   readonly bool _blockAfterMatchedSql;
   readonly TaskCompletionSource<(int SessionId, DbCommand Command)> _waiter = new(TaskCreationOptions.RunContinuationsAsynchronously);
   IDisposable? _listeners;
   IDisposable? _commands;

   ServerDatabaseCommandBlocker(ServerLock serverLock, Func<string, bool> matches, bool blockAfterMatchedSql)
   {
      _lock = serverLock;
      _matches = matches;
      _blockAfterMatchedSql = blockAfterMatchedSql;
   }

   public static async Task<ServerDatabaseCommandBlocker> BlockNextCommandAsync(IReservedDatabase database, Func<string, bool> matches, bool blockAfterMatchedSql = false)
   {
      ServerLock serverLock = database switch
      {
         IReservedDatabase<SqlConnection> sqlServer => await SqlServer.OpenAsync(sqlServer).ConfigureAwait(false),
         IReservedDatabase<NpgsqlConnection> postgreSql => await PostgreSql.OpenAsync(postgreSql).ConfigureAwait(false),
         IReservedDatabase<MySqlConnection> mySql => await MySql.OpenAsync(mySql).ConfigureAwait(false),
         _ => throw new InvalidOperationException($"{database} is no database of a SQL layer's.")
      };
      var blocker = new ServerDatabaseCommandBlocker(serverLock, matches, blockAfterMatchedSql);
      try
      {
         if(Convert.ToInt32(await ScalarAsync(serverLock.Holder, serverLock.TakeLockSql).ConfigureAwait(false), CultureInfo.InvariantCulture) != 1)
            throw new InvalidOperationException("The specification could not take its database lock.");
         blocker._listeners = DiagnosticListener.AllListeners.Subscribe(blocker);
         return blocker;
      }
      catch
      {
         await blocker.DisposeAsync().ConfigureAwait(false);
         throw;
      }
   }

   public Task<DbCommand> AwaitBlockedAsync(TimeSpan timeout) => AwaitLockWaitAsync(blocked: true, timeout);
   public Task AwaitUnblockedAsync(TimeSpan timeout) => AwaitLockWaitAsync(blocked: false, timeout);

   async Task<DbCommand> AwaitLockWaitAsync(bool blocked, TimeSpan timeout)
   {
      using var deadline = new CancellationTokenSource(timeout);
      var waiter = await _waiter.Task.WaitAsync(deadline.Token).ConfigureAwait(false);
      await using var read = _lock.Holder.CreateCommand();
      read.CommandText = _lock.GetBlockedSessionCountSql(waiter.SessionId);
      var expectedCount = blocked ? 1 : 0;
      while(Convert.ToInt32(await read.ExecuteScalarAsync(deadline.Token).ConfigureAwait(false), CultureInfo.InvariantCulture) != expectedCount)
         await Task.Delay(TimeSpan.FromMilliseconds(20), deadline.Token).ConfigureAwait(false);
      return waiter.Command;
   }

   public async Task DisconnectBlockedSessionAsync() => await _lock.DisconnectAsync((await _waiter.Task.ConfigureAwait(false)).SessionId).ConfigureAwait(false);

   static async Task<object?> ScalarAsync(DbConnection connection, string sql)
   {
      await using var command = connection.CreateCommand();
      command.CommandText = sql;
      return await command.ExecuteScalarAsync().ConfigureAwait(false);
   }

   void IObserver<DiagnosticListener>.OnNext(DiagnosticListener listener)
   {
      if(listener.Name == "Compze.Sql.Specifications")
         _commands = listener.Subscribe(this, eventName => eventName == "CommandTextAssigned");
   }

   void IObserver<KeyValuePair<string, object?>>.OnNext(KeyValuePair<string, object?> entry)
   {
      if(_waiter.Task.IsCompleted || entry.Value is not DbCommand { Connection: {} connection } command) return;
      if(!_lock.SharesDatabaseWith(connection)) return;
      if(_matches(command.CommandText) && _waiter.TrySetResult((_lock.GetSessionId(connection), command)))
         command.CommandText = _blockAfterMatchedSql
                                  ? command.CommandText.TrimEnd().TrimEnd(';') + "; " + _lock.WaitForLockSql
                                  : _lock.WaitForLockSql + command.CommandText;
   }

   public void OnCompleted() {}
   public void OnError(Exception error) => _waiter.TrySetException(error);

   public async ValueTask DisposeAsync()
   {
      _listeners?.Dispose();
      _commands?.Dispose();
      await _lock.DisposeAsync().ConfigureAwait(false);
   }
}
