using System.Data.Common;
using Compze.DbPool;
using Compze.Internals.Sql.Common.Commands;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tests.Infrastructure.Matrix;
using static Compze.Must.MustActions;

namespace Compze.Tessaging.Specifications.Administration.RemovedTypes;

public sealed class RejectedStart
{
   internal static async Task<RejectedStart> CaptureAsync(Func<Task> start)
   {
      var failure = (await InvokingAsync(start).Must().ThrowAsync<Exception>()).Which;
      while(failure.InnerException is {} cause) failure = cause;
      return new RejectedStart(failure.Message);
   }

   RejectedStart(string message) => Message = message;

   internal string Message { get; }

   string DeletionScript => Message[(Message.LastIndexOf($"{Environment.NewLine}{Environment.NewLine}", StringComparison.Ordinal) + 2 * Environment.NewLine.Length)..];

   internal IReadOnlyList<int> ExecuteDeletionSql(IReservedDatabase database)
   {
      using var connection = database.OpenConnection();
      ApplyStrictestClientSettings(connection);
      var deletedRows = new List<int>();
      foreach(var statement in DeletionScript.Split(Environment.NewLine))
      {
         var changedRows = Execute(connection, statement);
         if(statement.StartsWith("DELETE ", StringComparison.Ordinal)) deletedRows.Add(changedRows);
      }

      return deletedRows;
   }

   internal void ExecuteDeletionSqlAsOneCommand(IReservedDatabase database)
   {
      using var connection = database.OpenConnection();
      ApplyStrictestClientSettings(connection);
      Execute(connection, DeletionScript);
   }

   static void ApplyStrictestClientSettings(DbConnection connection) =>
      Execute(connection, TestEnv.SqlLayer.ValueFor(msSql: "SET QUOTED_IDENTIFIER OFF", pgSql: "SELECT 1", mySql: "SET SQL_SAFE_UPDATES = 1"));

   static int Execute(DbConnection connection, string sql)
   {
      using var command = connection.CreateCommand();
      return command.SetCommandText(sql).ExecuteNonQuery();
   }
}
