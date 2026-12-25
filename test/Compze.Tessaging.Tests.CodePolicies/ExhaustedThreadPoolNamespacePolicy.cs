using System.Reflection;
using Compze.Must;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.Tests.Infrastructure.Threading;
using Compze.Threading.Testing;
using Compze.xUnitBDD;

namespace Compze.Tessaging.Tests.CodePolicies;

public static class ExhaustedThreadPoolNamespacePolicy
{
   const string ExhaustedThreadPoolNamespace = "WithExhaustedThreadPool";

   const int MaxCallDepth = 6;

   [XF] public static void No_test_project_holds_every_thread_pool_thread_outside_its_WithExhaustedThreadPool_namespace() =>
      GetTestAssemblyMethods(type => !IsInExhaustedThreadPoolNamespace(type))
        .Where(method => method.GetCalledMethods().Any(IsThreadPoolExhaustingMethod))
        .Select(method => $"{method.GetSourceMemberFullName()} holds every thread-pool thread outside {method.DeclaringType!.Assembly.GetName().Name}.{ExhaustedThreadPoolNamespace}")
        .Distinct()
        .Order(StringComparer.Ordinal)
        .Must().SequenceEqual([]);

   [XF] public static void Every_specification_in_a_WithExhaustedThreadPool_namespace_holds_every_thread_pool_thread()
   {
      var specifications = GetTestAssemblyMethods(IsInExhaustedThreadPoolNamespace).Where(IsSpecification).ToList();
      specifications.Must().NotBeEmpty();
      specifications.Where(specification => !CallsTarget(specification, IsThreadPoolExhaustingMethod))
                    .Select(specification => $"{specification.DeclaringType!.FullName}.{specification.Name} doesn't hold every thread-pool thread")
                    .Order(StringComparer.Ordinal)
                    .Must().SequenceEqual([]);
   }

   static bool IsInExhaustedThreadPoolNamespace(Type type) =>
      type.Namespace == $"{type.Assembly.GetName().Name}.{ExhaustedThreadPoolNamespace}";

   static bool IsThreadPoolExhaustingMethod(MethodBase method) => IsThreadPoolExhaustingType(method.DeclaringType);

   static bool IsThreadPoolExhaustingType(Type? type) => type is not null && (type == typeof(ExhaustedThreadPool) || type == typeof(ExhaustedThreadPoolBX) || IsThreadPoolExhaustingType(type.DeclaringType));

   static bool IsSpecification(MethodBase method) => method.GetCustomAttributes(inherit: false).Any(attribute => IsXunitFactAttribute(attribute.GetType()));

   static bool IsXunitFactAttribute(Type? type) => type != null && (type.FullName == "Xunit.FactAttribute" || IsXunitFactAttribute(type.BaseType));

   const BindingFlags AllDeclaredMembers = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

   static IEnumerable<MethodBase> GetTestAssemblyMethods(Func<Type, bool> isIncluded)
   {
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();
      return AppDomain.CurrentDomain.AllCompzeAssemblies()
                      .Where(IsTestAssembly)
                      .SelectMany(assembly => assembly.GetTypes())
                      .Where(type => isIncluded(type) && !IsThreadPoolExhaustingType(type))
                      .SelectMany(type => type.GetMethods(AllDeclaredMembers).Concat<MethodBase>(type.GetConstructors(AllDeclaredMembers)));
   }

   static bool IsTestAssembly(Assembly assembly) => CompzeRepository.IsTestProject(assembly.GetName().Name!);

   static bool CallsTarget(MethodBase method, Func<MethodBase, bool> isTarget)
   {
      var visited = new HashSet<MethodBase>();
      var current = new List<MethodBase> { method };
      for(var depth = 0; depth < MaxCallDepth && current.Count > 0; depth++)
      {
         var called = current.Where(visited.Add).SelectMany(it => it.GetCalledMethods()).ToList();
         if(called.Any(isTarget)) return true;
         current = [..called.Where(it => it.DeclaringType is {} declaringType && IsTestAssembly(declaringType.Assembly))];
      }

      return false;
   }
}
