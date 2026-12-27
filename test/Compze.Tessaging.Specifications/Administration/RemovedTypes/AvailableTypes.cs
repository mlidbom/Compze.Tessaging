using Compze.DependencyInjection.Abstractions;
using Compze.Tests.AbstractionsOnlyTapi;
using Compze.TypeIdentifiers.DependencyInjection;

namespace Compze.Tessaging.Specifications.Administration.RemovedTypes;

[Flags]
public enum AvailableTypes
{
   Specifications = 1,

   Tapi = 2,
   All = Specifications | Tapi
}

static class AvailableTypesRegistrar
{
   internal static void RequireMappings(this IComponentRegistrar registrar, AvailableTypes types)
   {
      if(types.HasFlag(AvailableTypes.Specifications)) registrar.RequireTessagingSpecificationTypeMappings();
      if(types.HasFlag(AvailableTypes.Tapi)) registrar.RequireMappedTypesFromAssemblyContaining<GuestArrived>();
   }
}
