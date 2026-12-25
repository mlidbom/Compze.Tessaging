using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging._private.SqlLayer;

namespace Compze.Tessaging._internal.SqlLayer;

static class EndpointSchemaManagerRegistrar
{
   internal static IComponentRegistrar CreateSchemaManagerOnEndpointBuild<TSchemaManager>(this IComponentRegistrar registrar) where TSchemaManager : class =>
      registrar.Register(Singleton.For<EndpointSchemaManager>().CreatedBy((TSchemaManager _) => new EndpointSchemaManager()));
}
