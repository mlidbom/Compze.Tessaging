using System.Diagnostics;
using Compze.DependencyInjection.Abstractions;
using Compze.Sql.MicrosoftSql.Wiring;
using Compze.Sql.MySql.Wiring;
using Compze.Sql.PostgreSql.Wiring;

namespace Compze.Tests.Infrastructure.Matrix;

public static class MatrixDomainDatabaseRegistrations
{
   extension(SqlLayer @this)
   {
      public IComponentRegistrar DeclareDatabase(IComponentRegistrar registrar, string connectionStringName) => @this switch
      {
         SqlLayer.MsSql => registrar.MsSqlDomainDatabase(connectionStringName),
         SqlLayer.MySql => registrar.MySqlDomainDatabase(connectionStringName),
         SqlLayer.PgSql => registrar.PgSqlDomainDatabase(connectionStringName),
         _ => throw new UnreachableException($"{@this} is not a {nameof(SqlLayer)}.")
      };

      public IComponentRegistrar DeclareDatabase(IComponentRegistrar registrar, string databaseName, string connectionString) => @this switch
      {
         SqlLayer.MsSql => registrar.MsSqlDomainDatabase(databaseName, connectionString),
         SqlLayer.MySql => registrar.MySqlDomainDatabase(databaseName, connectionString),
         SqlLayer.PgSql => registrar.PgSqlDomainDatabase(databaseName, connectionString),
         _ => throw new UnreachableException($"{@this} is not a {nameof(SqlLayer)}.")
      };
   }
}
