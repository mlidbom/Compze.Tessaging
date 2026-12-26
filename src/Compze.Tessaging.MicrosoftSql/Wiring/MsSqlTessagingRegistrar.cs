using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Sql.Common.ProcessLocks;
using Compze.Internals.Sql.Common.TestPools;
using Compze.Internals.Sql.SerializedData;
using Compze.Internals.Sql.SerializedData.Wiring;
using Compze.Internals.Sql.MicrosoftSql.Connections;
using Compze.Internals.Sql.MicrosoftSql.Schema;
using Compze.Internals.Sql.MicrosoftSql.Wiring;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.MicrosoftSql._private;
using Compze.Internals.TypeIdentifiers.Interning;
using Compze.Internals.TypeIdentifiers.Interning.MicrosoftSql.Wiring;

namespace Compze.Tessaging.MicrosoftSql.Wiring;

///<summary>Registers SQL Server storage for exactly-once endpoints.</summary>
public static class MsSqlTessagingRegistrar
{
   ///<summary>Stores an exactly-once endpoint's inbox, outbox and known endpoints in its domain database. First<br/>
   /// declare the database with <c>MsSqlDomainDatabase</c>. It adds the tables to the database's schema. A<br/>
   /// migration of the database's serialized data includes the tessages in them.</summary>
   public static IComponentRegistrar MsSqlTessagingSqlLayer(this IComponentRegistrar registrar) =>
      registrar.MsSqlTypeIdInterner()
               .MsSqlDatabaseProcessLocks()
               .RegisterEndpointTableNumbering((PooledDomainDatabase database, EndpointId endpoint) => database.GetOrAssignEndpointNumber(endpoint.Value))
               .CreateSchemaManagerOnEndpointBuild<MsSqlSqlLayerSchemaManager>()
               .RegisterHostedEndpointTables(endpoint => endpoint.MsSqlSchemaContribution((EndpointTableSet tables) => MsSqlInboxSqlLayer.SchemaCreationSql(tables))
                                                                            .MsSqlSchemaContribution((EndpointTableSet tables) => MsSqlOutboxSqlLayer.SchemaCreationSql(tables))
                                                                            .MsSqlSchemaContribution((EndpointTableSet tables) => MsSqlPeerRegistrySqlLayer.SchemaCreationSql(tables)))
               .MsSqlSchemaContribution(MsSqlEndpointCatalogSqlLayer.SchemaCreationSql)
               .Register(
         Singleton.ForSet<ITessagingSqlLayer.IDomainDatabaseFailures>().CreatedBy(() => new MsSqlDomainDatabaseFailures()),
         Singleton.For<ITessagingSqlLayer.IEndpointCatalogSqlLayer>()
                  .CreatedBy((IMsSqlConnectionPool endpointSqlConnection, MsSqlSqlLayerSchemaManager schemaManager, IDatabaseProcessLocks processLocks) => new MsSqlEndpointCatalogSqlLayer(endpointSqlConnection, schemaManager, processLocks)),
         //sqlcmd connects with QUOTED_IDENTIFIER off, and then SQL Server rejects a deletion from a table with a filtered index.
         Singleton.For<DeletionSqlDialect>().Instance(new DeletionSqlDialect(falseLiteral: "0", sessionSettings: ["SET QUOTED_IDENTIFIER ON;"])),
         Singleton.For<StoredTypes>()
                  .CreatedBy((ITypeIdInterner interner, ITypeIdInternerPersistence interned) => new StoredTypes(interner.TryGetTypeId, interner.FindLastKnownName, interner.GetOrInternId, interned.FindIdBySpelling)),
         Singleton.For<ITessagingSqlLayer.IOutboxSqlLayer>()
                  .CreatedBy((IMsSqlConnectionPool endpointSqlConnection, MsSqlSqlLayerSchemaManager schemaManager, ITypeIdInterner typeIdInterner, StoredTypes storedTypes, DeletionSqlDialect dialect, EndpointTableSet tables) => new MsSqlOutboxSqlLayer(endpointSqlConnection, schemaManager, typeIdInterner, storedTypes, dialect, tables)),
         Singleton.For<ITessagingSqlLayer.IInboxSqlLayer>()
                  .CreatedBy((IMsSqlConnectionPool endpointSqlConnection, MsSqlSqlLayerSchemaManager schemaManager, ITypeIdInterner typeIdInterner, StoredTypes storedTypes, EndpointTableSet tables) => new MsSqlInboxSqlLayer(endpointSqlConnection, schemaManager, typeIdInterner, storedTypes, tables)),
         Singleton.For<ITessagingSqlLayer.IPeerRegistrySqlLayer>()
                  .CreatedBy((IMsSqlConnectionPool endpointSqlConnection, MsSqlSqlLayerSchemaManager schemaManager, EndpointTableSet tables) => new MsSqlPeerRegistrySqlLayer(endpointSqlConnection, schemaManager, tables)))
               .EndpointTessagesMigration((ITypeIdInterner interner, int internedId) => interner.TryGetTypeId(internedId, out var typeId) ? typeId : null)
               .SerializedDataStore(Singleton.ForSet<ISerializedDataStoreMigrator>().CreatedBy((EndpointTessagesMigration endpoints) => new MsSqlEndpointTessagesMigrator(endpoints)));
}
