using Compze.DependencyInjection.Abstractions;
using Compze.TypeIdentifiers.DependencyInjection;

namespace Compze.Tessaging.PerformanceSpecifications;

static class PerformanceSpecificationTypeMappings
{
   internal static IComponentRegistrar RequirePerformanceSpecificationTypeMappings(this IComponentRegistrar @this) =>
      @this.RequireMappedTypesFromAssemblyContaining<AssemblyTypeMapper>();
}
