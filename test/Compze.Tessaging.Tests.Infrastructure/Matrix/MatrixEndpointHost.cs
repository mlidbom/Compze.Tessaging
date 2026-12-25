using Compze.Tests.Infrastructure.Matrix;
using Compze.DbPool;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Internals.Testing;
using Compze.Sql.Testing;

namespace Compze.Tessaging.Tests.Infrastructure.Matrix;

public static class MatrixEndpointHost
{
   public static TestingEndpointHost Create(TestDatabaseSchemas schemas = TestDatabaseSchemas.CreatedByPool, CommitDurability durability = CommitDurability.Fastest, Action<IComponentRegistrar>? registerFurtherSqlLayers = null)
   {
      var (sqlLayer, transport) = (TestEnv.SqlLayer, TestEnv.Transport);
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      sqlLayer.RegisterDbPool(builder.Registrar, schemas, durability: durability);
      return TestingEndpointHost.Create(builder, registrar => transport.RegisterEndpointTransport(registrar), GetPersistenceConfiguration(sqlLayer, registerFurtherSqlLayers));
   }

   public static TestingEndpointHost Create(IDependencyInjectionContainer rootContainer, Action<IComponentRegistrar>? registerFurtherSqlLayers = null)
   {
      var transport = TestEnv.Transport;
      return TestingEndpointHost.Create(rootContainer, registrar => transport.RegisterEndpointTransport(registrar), GetPersistenceConfiguration(TestEnv.SqlLayer, registerFurtherSqlLayers));
   }

   static Action<ExactlyOnceEndpointBuilder> GetPersistenceConfiguration(SqlLayer layer, Action<IComponentRegistrar>? registerFurtherSqlLayers) =>
      TestingEndpointHost.UseDatabasePerEndpointId((registrar, name) => layer.DeclareDatabase(registrar, name),
                                                   registrar =>
                                                   {
                                                      layer.RegisterTessagingSqlLayer(registrar);
                                                      registerFurtherSqlLayers?.Invoke(registrar);
                                                      return registrar;
                                                   });
}
