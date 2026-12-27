using Compze.DependencyInjection.Abstractions;
using Compze.TypeIdentifiers.DependencyInjection;

namespace Compze.Tessaging.Tests.Infrastructure;

public static class TessagingTestTypeMappings
{
   public static IComponentRegistrar RequireTessagingTestTypeMappings(this IComponentRegistrar @this) =>
      @this.RequireMappedTypesFromAssemblyContaining<AssemblyTypeMapper>();
}
