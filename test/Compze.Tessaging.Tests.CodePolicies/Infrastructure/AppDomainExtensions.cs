using System.Reflection;

namespace Compze.Tessaging.Tests.CodePolicies.Infrastructure;

static class AppDomainExtensions
{
   extension(AppDomain @this)
   {
      public IReadOnlyList<Assembly> AllCompzeAssemblies() =>
         [
            .. @this.GetAssemblies()
                    .Where(IsCompzeAssembly)
         ];

      public IReadOnlyList<Type> AllCompzeTypes() =>
         [
            .. @this.AllCompzeAssemblies()
                    .SelectMany(assembly => assembly.GetTypes())
         ];

      public IReadOnlyList<Assembly> AllCompzeLibraryAssemblies() =>
         [
            .. @this.GetAssemblies()
                    .Where(IsCompzeLibraryAssembly)
         ];

      public IReadOnlyList<Type> AllCompzeLibraryTypes() =>
         [
            .. @this.AllCompzeLibraryAssemblies()
                    .SelectMany(assembly => assembly.GetTypes())
         ];
   }

   static bool IsCompzeAssembly(Assembly assembly) => !assembly.IsDynamic && CompzeRepository.IsRepoProject(assembly.GetName().Name!);

   static bool IsCompzeLibraryAssembly(Assembly assembly) => !assembly.IsDynamic && CompzeRepository.IsLibraryProject(assembly.GetName().Name!);
}
