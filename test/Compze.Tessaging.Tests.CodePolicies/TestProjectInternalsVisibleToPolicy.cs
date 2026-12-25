using System.Reflection;
using System.Runtime.CompilerServices;
using Compze.SystemBX;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.Must;
using Compze.xUnitBDD;

namespace Compze.Tessaging.Tests.CodePolicies;

public static class TestProjectInternalsVisibleToPolicy
{
   [XF] public static void Only_test_projects_with_Internals_in_their_name_receive_InternalsVisibleTo_grants()
   {
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();

      var violations = AppDomain.CurrentDomain.AllCompzeAssemblies()
                                .SelectMany(assembly => assembly.GetCustomAttributes<InternalsVisibleToAttribute>()
                                                                .Select(grant => grant.AssemblyName.Split(',')[0].Trim())
                                                                .Where(consumer => CompzeRepository.IsTestProject(consumer) && !consumer.ContainsOrdinal("Internals") && !consumer.ContainsOrdinal("InternalSpecifications"))
                                                                .Select(consumer => $"{assembly.GetName().Name} grants InternalsVisibleTo the ordinary test project {consumer}"))
                                .Distinct()
                                .Order(StringComparer.Ordinal)
                                .ToList();

      violations.Must().SequenceEqual(Array.Empty<string>());
   }
}
