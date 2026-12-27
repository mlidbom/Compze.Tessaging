using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Tests.Infrastructure;
using Compze.TypeIdentifiers.DependencyInjection;

namespace Compze.Tessaging.IntegrationSpecifications;

public static class IntegrationSpecificationTypeMappings
{
   public static IComponentRegistrar RequireIntegrationSpecificationTypeMappings(this IComponentRegistrar @this) =>
      @this.RequireTessagingTestTypeMappings()
           .RequireMappedTypesFromAssemblyContaining<AssemblyTypeMapper>();
}
