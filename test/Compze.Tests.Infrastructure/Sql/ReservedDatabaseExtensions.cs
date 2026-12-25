using System.Data.Common;
using System.Globalization;
using Compze.DbPool;
using Compze.DbPool.MicrosoftSql;
using Compze.DbPool.MySql;
using Compze.DbPool.PostgreSql;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;

namespace Compze.Tests.Infrastructure.Sql;

public static class ReservedDatabaseExtensions
{
   extension(IReservedDatabase @this)
   {
      public IReservedDatabase WithConnectionSettings(Action<SqlConnectionStringBuilder> sqlServer, Action<NpgsqlConnectionStringBuilder> postgreSql, Action<MySqlConnectionStringBuilder> mySql) => @this switch
      {
         IReservedDatabase<SqlConnection> database => database.WithConnectionSettings(sqlServer),
         IReservedDatabase<NpgsqlConnection> database => database.WithConnectionSettings(postgreSql),
         IReservedDatabase<MySqlConnection> database => database.WithConnectionSettings(mySql),
         _ => throw new InvalidOperationException($"{@this} is no database of a SQL layer's.")
      };

      public IReservedDatabase WithIndependentSessions() =>
         @this.WithConnectionSettings(sqlServer: it =>
                                      {
                                         it.Pooling = false;
                                         it.Enlist = false;
                                      },
                                      postgreSql: it =>
                                      {
                                         it.Pooling = false;
                                         it.Enlist = false;
                                      },
                                      mySql: it =>
                                      {
                                         it.Pooling = false;
                                         it.AutoEnlist = false;
                                      });

      public void Reserve() => @this.OpenConnection().Dispose();

      public DbConnection OpenIndependentSession() => @this.WithIndependentSessions().OpenConnection();

      public Task<DbConnection> OpenIndependentSessionAsync() => @this.WithIndependentSessions().OpenConnectionAsync();

      public string GetDatabaseDescription()
      {
         using var session = @this.OpenIndependentSession();
         return $"{session.Database} on server {session.DataSource}";
      }

      public long CountRowsByTableSuffix(string tableSuffix)
      {
         using var session = @this.OpenIndependentSession();
         var table = GetTableBySuffix(session, tableSuffix);
         using var command = session.CreateCommand();
         command.CommandText = $"SELECT COUNT(*) FROM {table}";
         return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
      }
   }

   static string GetTableBySuffix(DbConnection session, string tableSuffix)
   {
      using var command = session.CreateCommand();
      command.CommandText = session switch
      {
         SqlConnection => "SELECT name FROM sys.tables WHERE name LIKE @Pattern",
         NpgsqlConnection => "SELECT table_name FROM information_schema.tables WHERE table_schema = current_schema() AND UPPER(table_name) LIKE @Pattern",
         MySqlConnection => "SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND UPPER(TABLE_NAME) LIKE @Pattern",
         _ => throw new InvalidOperationException($"{session} is no connection of a SQL layer's.")
      };
      var pattern = command.CreateParameter();
      pattern.ParameterName = "Pattern";
      pattern.Value = session is SqlConnection ? $"%[_]{tableSuffix}" : $"%\\_{tableSuffix.ToUpperInvariant()}";
      command.Parameters.Add(pattern);
      var tables = new List<string>();
      using(var reader = command.ExecuteReader())
         while(reader.Read()) tables.Add(reader.GetString(0));
      return tables.Single();
   }
}
