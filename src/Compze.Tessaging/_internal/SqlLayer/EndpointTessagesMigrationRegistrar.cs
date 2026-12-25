using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.TessageBus._private;
using Compze.Tessaging._private.SqlLayer;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._internal.SqlLayer;

static class EndpointTessagesMigrationRegistrar
{
   extension(IComponentRegistrar @this)
   {
      internal IComponentRegistrar EndpointTessagesMigration<TTypeIdInterner>(Func<TTypeIdInterner, int, TypeId?> resolveInternedTypeId)
         where TTypeIdInterner : class =>
         TessagingSerializer.RequireSerializationTypeMappings(@this)
                            .Register(Singleton.For<EndpointTessagesMigration>()
                                               .CreatedBy((ITessagingSqlLayer.IEndpointCatalogSqlLayer catalog, EndpointTableNumbering numbering, ITypeMap typeMap, TTypeIdInterner interner)
                                                             => new EndpointTessagesMigration(catalog, numbering, typeMap, internedId => resolveInternedTypeId(interner, internedId))));
   }
}
