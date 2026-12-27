using System.Reflection;
using System.Runtime.CompilerServices;
using Compze.SystemBX;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.Must;
using Compze.xUnitBDD;

namespace Compze.Tessaging.Tests.CodePolicies;

public static class AssemblyScanCoveragePolicy
{
   [XF] public static void Every_src_projects_assembly_is_loaded_for_scanning() =>
      FindProjectsNotLoadedForScanning(CompzeRepository.LibraryProjectNames).Must().SequenceEqual([]);

   [XF] public static void Every_test_projects_assembly_is_loaded_for_scanning() =>
      FindProjectsNotLoadedForScanning(CompzeRepository.TestProjectNames).Must().SequenceEqual([]);

   [XF] public static void Every_website_projects_assembly_is_loaded_for_scanning() =>
      FindProjectsNotLoadedForScanning(CompzeRepository.WebsiteProjectNames).Must().SequenceEqual([]);

   [XF] public static void Every_InternalsVisibleTo_consumer_that_exists_in_the_repo_is_loaded_for_scanning()
   {
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();
      var loadedAssemblyNames = AppDomain.CurrentDomain.AllCompzeAssemblies().Select(it => it.GetName().Name!).ToHashSet(StringComparer.Ordinal);

      var violations = AppDomain.CurrentDomain.AllCompzeAssemblies()
                      .SelectMany(assembly => assembly.GetCustomAttributes<InternalsVisibleToAttribute>()
                                             .Select(grant => grant.AssemblyName.Split(',')[0].Trim())
                                             .Where(consumer => consumer.StartsWithOrdinal("Compze")
                                                             && !loadedAssemblyNames.Contains(consumer)
                                                             && CompzeRepository.IsRepoProject(consumer))
                                             .Select(consumer => $"{assembly.GetName().Name} grants InternalsVisibleTo {consumer}, which is not loaded for scanning"))
                      .Distinct()
                      .Order(StringComparer.Ordinal)
                      .ToList();

      violations.Must().SequenceEqual(Array.Empty<string>());
   }

   static IReadOnlyList<string> FindProjectsNotLoadedForScanning(IEnumerable<string> projectNames)
   {
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();
      var loadedAssemblyNames = AppDomain.CurrentDomain.AllCompzeAssemblies().Select(it => it.GetName().Name!).ToHashSet(StringComparer.Ordinal);

      return [.. projectNames.Where(projectName => !loadedAssemblyNames.Contains(projectName))
                             .Select(projectName => $"{projectName} is not loaded for scanning")
                             .Order(StringComparer.Ordinal)];
   }
}
