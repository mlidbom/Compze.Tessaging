using System.Diagnostics;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Tessaging.MicrosoftSql.Wiring;
using Compze.Tessaging.MySql.Wiring;
using Compze.Tessaging.PostgreSql.Wiring;
using Compze.Tests.Infrastructure.Matrix;

namespace Compze.Tessaging.Tests.Infrastructure.Matrix;

public static class MatrixEndpointPersistenceRegistrations
{
   extension(IComponentRegistrar @this)
   {
      public IComponentRegistrar RegisterMatrixEndpointPersistence(string connectionStringName)
      {
         var layer = TestEnv.SqlLayer;
         return layer.RegisterTessagingSqlLayer(layer.DeclareDatabase(@this.RegisterMatrixDbPoolIfNeeded(), connectionStringName));
      }
   }

   extension(SqlLayer @this)
   {
      internal IComponentRegistrar RegisterTessagingSqlLayer(IComponentRegistrar registrar) => @this switch
      {
         SqlLayer.MsSql => registrar.MsSqlTessagingSqlLayer(),
         SqlLayer.MySql => registrar.MySqlTessagingSqlLayer(),
         SqlLayer.PgSql => registrar.PgSqlTessagingSqlLayer(),
         _ => throw new UnreachableException($"{@this} is not a {nameof(SqlLayer)}.")
      };
   }
}
