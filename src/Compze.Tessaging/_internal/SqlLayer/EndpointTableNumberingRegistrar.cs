using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging._private.SqlLayer;
using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging._internal.SqlLayer;

static class EndpointTableNumberingRegistrar
{
   internal static IComponentRegistrar RegisterEndpointTableNumbering<TPooledDatabase>(this IComponentRegistrar registrar, Func<TPooledDatabase, EndpointId, int?> getEndpointNumber)
      where TPooledDatabase : class =>
      registrar.Register(registrar.IsRegistered<TPooledDatabase>()
                            ? Singleton.For<EndpointTableNumbering>().CreatedBy((TPooledDatabase database) => new EndpointTableNumbering(endpoint => getEndpointNumber(database, endpoint)))
                            : Singleton.For<EndpointTableNumbering>().Instance(EndpointTableNumbering.NoNumbers));

   internal static IComponentRegistrar RegisterHostedEndpointTables(this IComponentRegistrar registrar, Action<IComponentRegistrar> contribute)
   {
      if(registrar.IsRegistered<EndpointTableSet>()) contribute(registrar);
      return registrar;
   }
}
