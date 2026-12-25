using System.Data.Common;
using Compze.DbPool;

namespace Compze.Tests.Infrastructure.Sql;

static class DatabaseDeadlock
{
   internal static async Task<DbException> GetVictimExceptionAsync(IReservedDatabase database)
   {
      await using var firstConnection = database.OpenIndependentSession();
      await using var secondConnection = database.OpenIndependentSession();
      await using var setup = firstConnection.CreateCommand();
      setup.CommandText = "CREATE TABLE DeadlockRows (Id INT NOT NULL PRIMARY KEY, Amount INT NOT NULL)";
      await setup.ExecuteNonQueryAsync();
      try
      {
         setup.CommandText = "INSERT INTO DeadlockRows (Id, Amount) VALUES (1, 0), (2, 0)";
         await setup.ExecuteNonQueryAsync();
         return await DeadlockAsync(firstConnection, secondConnection);
      }
      finally
      {
         setup.CommandText = "DROP TABLE DeadlockRows";
         await setup.ExecuteNonQueryAsync();
      }
   }

   static async Task<DbException> DeadlockAsync(DbConnection firstConnection, DbConnection secondConnection)
   {
      await using var firstTransaction = await firstConnection.BeginTransactionAsync();
      await using var secondTransaction = await secondConnection.BeginTransactionAsync();
      await UpdateAsync(firstTransaction, 1);
      await UpdateAsync(secondTransaction, 2);

      return await RunConflictingUpdatesAsync(firstTransaction, secondTransaction);
   }

   static async Task<DbException> RunConflictingUpdatesAsync(DbTransaction firstTransaction, DbTransaction secondTransaction)
   {
      var outcomes = await Task.WhenAll(TryUpdateAsync(firstTransaction, 2), TryUpdateAsync(secondTransaction, 1));
      return outcomes.OfType<DbException>().Single();

      static async Task<DbException?> TryUpdateAsync(DbTransaction transaction, int row)
      {
         try
         {
            await UpdateAsync(transaction, row);
            return null;
         }
         catch(DbException victimException)
         {
            return victimException;
         }
      }
   }

   static async Task UpdateAsync(DbTransaction transaction, int row)
   {
      await using var command = transaction.Connection!.CreateCommand();
      command.Transaction = transaction;
      command.CommandText = row == 1
                               ? "UPDATE DeadlockRows SET Amount = Amount + 1 WHERE Id = 1"
                               : "UPDATE DeadlockRows SET Amount = Amount + 1 WHERE Id = 2";
      await command.ExecuteNonQueryAsync();
   }
}
