using Compze.Must;
using Compze.SystemBX;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.xUnitBDD;

namespace Compze.Tessaging.Tests.CodePolicies;

public static class StoreIndependencePolicy
{
   [XF] public static void Nothing_here_depends_on_a_store() =>
      CompzeRepository.ProjectNames
                      .Where(project => project != typeof(StoreIndependencePolicy).Assembly.GetName().Name)
                      .SelectMany(project => DependencyPaths.Find(project, IsStore))
                      .Must().SequenceEqual(Array.Empty<string>());

   [XF] public static void Nor_do_the_code_policies() =>
      DirectDependencies.All.Where(IsStore).Order(StringComparer.Ordinal).Must().SequenceEqual(Array.Empty<string>());

   static bool IsStore(string project) =>
      project.StartsWith("Compze.Teventive", StringComparison.OrdinalIgnoreCase) || project.StartsWith("Compze.DocumentDb", StringComparison.OrdinalIgnoreCase);
}
