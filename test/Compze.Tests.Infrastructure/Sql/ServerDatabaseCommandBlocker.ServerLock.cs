using System.Data.Common;

namespace Compze.Tests.Infrastructure.Sql;

public sealed partial class ServerDatabaseCommandBlocker
{
   abstract class ServerLock : IAsyncDisposable
   {
      internal abstract DbConnection Holder { get; }
      internal bool SharesDatabaseWith(DbConnection connection) =>
         connection.GetType() == Holder.GetType() && connection.DataSource == Holder.DataSource && connection.Database == Holder.Database;

      internal abstract string TakeLockSql { get; }
      internal abstract string WaitForLockSql { get; }
      internal abstract string GetBlockedSessionCountSql(int waiter);
      internal abstract int GetSessionId(DbConnection connection);
      internal abstract Task DisconnectAsync(int waiter);
      public ValueTask DisposeAsync() => Holder.DisposeAsync();
   }
}
