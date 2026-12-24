using Compze.Must;
using Compze.SystemBX;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.xUnitBDD;

namespace Compze.Tessaging.Tests.CodePolicies;

///<summary>The stores, Teventive's and the document db, depend on Tessaging, so nothing here, the test projects included, depends on them,<br/>
/// directly or through another project or package. Their repository could otherwise release nothing before this one, nor this one<br/>
/// before it.</summary>
public static class StoreIndependencePolicy
{
   [XF] public static void Nothing_here_depends_on_a_store() =>
      CompzeRepository.LibraryProjectNames.Concat(CompzeRepository.TestProjectNames)
                      .Where(project => project != typeof(StoreIndependencePolicy).Assembly.GetName().Name)
                      .SelectMany(project => DependencyPaths.Find(project, IsStore))
                      .Must().SequenceEqual(Array.Empty<string>());

   ///<summary>The restore graph holds what this project depends on, but not the project itself, which <see cref="Nothing_here_depends_on_a_store"/><br/>
   /// therefore leaves out: a store it referenced itself would be in the graph.</summary>
   [XF] public static void Nor_do_the_code_policies() =>
      DirectDependencies.All.Where(IsStore).Order(StringComparer.Ordinal).Must().SequenceEqual(Array.Empty<string>());

   static bool IsStore(string project) =>
      project.StartsWith("Compze.Teventive", StringComparison.OrdinalIgnoreCase) || project.StartsWith("Compze.DocumentDb", StringComparison.OrdinalIgnoreCase);
}
