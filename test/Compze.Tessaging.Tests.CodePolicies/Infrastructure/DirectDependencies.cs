using System.Text.Json;
using Compze.Internals.Contracts;
using static Compze.Internals.Contracts.Contract;

namespace Compze.Tessaging.Tests.CodePolicies.Infrastructure;

static class DirectDependencies
{
   static readonly IReadOnlyDictionary<string, HashSet<string>> DependenciesByProjectOrPackage = ReadRestoreGraph();

   public static IEnumerable<string> All => DependenciesByProjectOrPackage.Keys;

   public static IReadOnlySet<string> GetFor(string projectOrPackageName)
   {
      State.Assert(DependenciesByProjectOrPackage.ContainsKey(projectOrPackageName),
                   () => $"The code policy restore graph doesn't list {projectOrPackageName}: make the test project depend on it, directly or not, so that the policies can judge it.");
      return DependenciesByProjectOrPackage[projectOrPackageName];
   }

   static IReadOnlyDictionary<string, HashSet<string>> ReadRestoreGraph()
   {
      var graphPath = Path.Combine(Path.GetDirectoryName(typeof(DirectDependencies).Assembly.Location)!, "CodePolicyRestoreGraph.json");
      using var graph = JsonDocument.Parse(File.ReadAllText(graphPath));
      var dependencies = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
      foreach(var target in graph.RootElement.GetProperty("targets").EnumerateObject())
      foreach(var library in target.Value.EnumerateObject())
      {
         var package = library.Name.Split('/')[0];
         if(!dependencies.TryGetValue(package, out var direct))
            dependencies.Add(package, direct = new HashSet<string>(StringComparer.OrdinalIgnoreCase));
         if(library.Value.TryGetProperty("dependencies", out var packages))
            direct.UnionWith(packages.EnumerateObject().Select(dependency => dependency.Name));

         if(library.Value.TryGetProperty("frameworkReferences", out var frameworks))
            foreach(var framework in frameworks.EnumerateArray())
            {
               var frameworkName = framework.GetString()!;
               direct.Add(frameworkName);
               dependencies.TryAdd(frameworkName, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            }
      }

      return dependencies;
   }
}
