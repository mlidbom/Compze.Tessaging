using Compze.Internals.Contracts;
using Compze.DbPool;
using Compze.Sql.MicrosoftSql.Testing;
using Compze.Sql.MySql.Testing;
using Compze.Sql.PostgreSql.Testing;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Sql.Testing;
using System.Diagnostics;

namespace Compze.Tests.Infrastructure.Matrix;

public static class MatrixDbPoolRegistrations
{
   //review-naming: MatrixDbPoolRegistrations in the suite's matrix composition.
   extension(IComponentRegistrar @this)
   {
      public IComponentRegistrar RegisterMatrixDbPoolIfNeeded(TestDatabaseSchemas schemas = TestDatabaseSchemas.CreatedByPool, CommitDurability durability = CommitDurability.Fastest) =>
         @this.RegisterMatrixDbPoolIfNeeded(reservationLength: null, schemas, durability);

      public IComponentRegistrar RegisterMatrixDbPoolIfNeeded(TimeSpan reservationLength, TestDatabaseSchemas schemas = TestDatabaseSchemas.CreatedByPool,
                                                                       CommitDurability durability = CommitDurability.Fastest) =>
         @this.RegisterMatrixDbPoolIfNeeded((TimeSpan?)reservationLength, schemas, durability);

      public IComponentRegistrar RegisterSingleConnectionMatrixDbPool() =>
         @this.RegisterMatrixDbPoolWithConnectionLimit(1);

      public IComponentRegistrar RegisterMatrixDbPoolWithConnectionLimit(int maximumConnections)
      {
         Contract.State.Assert(!@this.IsClone && !@this.IsRegistered<IDbPool>(), () => "Select the pool on the root, once.");
         return TestEnv.SqlLayer.RegisterDbPoolWithConnectionLimit(@this, TestDatabaseSchemas.CreatedByUsers, maximumConnections);
      }

      IComponentRegistrar RegisterMatrixDbPoolIfNeeded(TimeSpan? reservationLength, TestDatabaseSchemas schemas, CommitDurability durability)
      {
         if(@this.IsRegistered<IDbPool>()) return @this;
         Contract.State.Assert(!@this.IsClone, () => "Select the pool on the root before cloning.");
         return TestEnv.SqlLayer.RegisterDbPool(@this, schemas, reservationLength, durability);
      }
   }

   extension(SqlLayer @this)
   {
      public IComponentRegistrar RegisterDbPool(IComponentRegistrar registrar, TestDatabaseSchemas schemas = TestDatabaseSchemas.CreatedByPool, TimeSpan? reservationLength = null,
                                                CommitDurability durability = CommitDurability.Fastest) => @this switch
      {
         SqlLayer.MsSql => reservationLength is {} length ? registrar.MsSqlTestDatabases(length, schemas, durability: durability) : registrar.MsSqlTestDatabases(schemas, durability: durability),
         SqlLayer.MySql => reservationLength is {} length ? registrar.MySqlTestDatabases(length, schemas, durability: durability) : registrar.MySqlTestDatabases(schemas, durability: durability),
         SqlLayer.PgSql => reservationLength is {} length ? registrar.PgSqlTestDatabases(length, schemas, durability: durability) : registrar.PgSqlTestDatabases(schemas, durability: durability),
         _ => throw new UnreachableException($"{@this} is not a {nameof(SqlLayer)}.")
      };

      IComponentRegistrar RegisterDbPoolWithConnectionLimit(IComponentRegistrar registrar, TestDatabaseSchemas schemas, int maximumConnections) => @this switch
      {
         SqlLayer.MsSql => registrar.MsSqlTestDatabases(schemas, connectionSettings: it =>
         {
            it.MinPoolSize = 0;
            it.MaxPoolSize = maximumConnections;
         }),
         SqlLayer.MySql => registrar.MySqlTestDatabases(schemas, connectionSettings: it =>
         {
            it.MinimumPoolSize = 0;
            it.MaximumPoolSize = checked((uint)maximumConnections);
         }),
         SqlLayer.PgSql => registrar.PgSqlTestDatabases(schemas, connectionSettings: it =>
         {
            it.MinPoolSize = 0;
            it.MaxPoolSize = maximumConnections;
         }),
         _ => throw new UnreachableException($"{@this} is not a {nameof(SqlLayer)}.")
      };
   }
}
