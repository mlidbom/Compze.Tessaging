using Compze.Tessaging.Validation;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.xUnitBDD;

namespace Compze.Tessaging.Tests.CodePolicies;

public static class TessageTypeDesignPolicy
{
   [XF] public static void Every_tessage_type_declared_in_a_Compze_library_assembly_fulfills_the_tessage_type_design_rules()
   {
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();
      TessageTypeDesignRules.AssertFulfilledByAllTessageTypesIn(AppDomain.CurrentDomain.AllCompzeLibraryAssemblies());
   }
}
