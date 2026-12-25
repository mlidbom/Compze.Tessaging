using System.Reflection;
using Compze.Must;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.Tests.Infrastructure.Threading;
using Compze.Threading.Testing;
using Compze.xUnitBDD;

namespace Compze.Tessaging.Tests.CodePolicies;

public static class EveryThreadPoolThreadHeldNamespacePolicy
{
   const string EveryThreadPoolThreadHeldNamespace = "WithEveryThreadPoolThreadHeld";

   const int MaxCallDepth = 6;

   [XF] public static void No_test_project_holds_every_thread_pool_thread_outside_its_WithEveryThreadPoolThreadHeld_namespace() =>
      GetTestAssemblyMethods(type => !IsInEveryThreadPoolThreadHeldNamespace(type))
        .Where(method => method.GetCalledMethods().Any(IsThreadPoolHoldMethod))
        .Select(method => $"{method.GetSourceMemberFullName()} holds every thread-pool thread outside {method.DeclaringType!.Assembly.GetName().Name}.{EveryThreadPoolThreadHeldNamespace}")
        .Distinct()
        .Order(StringComparer.Ordinal)
        .Must().SequenceEqual([]);

   [XF] public static void Every_specification_in_a_WithEveryThreadPoolThreadHeld_namespace_holds_every_thread_pool_thread()
   {
      var specifications = GetTestAssemblyMethods(IsInEveryThreadPoolThreadHeldNamespace).Where(IsSpecification).ToList();
      specifications.Must().NotBeEmpty();
      specifications.Where(specification => !CallsTarget(specification, IsThreadPoolHoldMethod))
                    .Select(specification => $"{specification.DeclaringType!.FullName}.{specification.Name} doesn't hold every thread-pool thread")
                    .Order(StringComparer.Ordinal)
                    .Must().SequenceEqual([]);
   }

   static bool IsInEveryThreadPoolThreadHeldNamespace(Type type) =>
      type.Namespace == $"{type.Assembly.GetName().Name}.{EveryThreadPoolThreadHeldNamespace}";

   static bool IsThreadPoolHoldMethod(MethodBase method) => IsThreadPoolHoldType(method.DeclaringType);

   static bool IsThreadPoolHoldType(Type? type) => type is not null && (type == typeof(ExhaustedThreadPool) || type == typeof(ExhaustedThreadPoolBX) || IsThreadPoolHoldType(type.DeclaringType));

   static bool IsSpecification(MethodBase method) => method.GetCustomAttributes(inherit: false).Any(attribute => IsXunitFactAttribute(attribute.GetType()));

   static bool IsXunitFactAttribute(Type? type) => type != null && (type.FullName == "Xunit.FactAttribute" || IsXunitFactAttribute(type.BaseType));

   const BindingFlags AllDeclaredMembers = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

   static IEnumerable<MethodBase> GetTestAssemblyMethods(Func<Type, bool> isIncluded)
   {
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();
      return AppDomain.CurrentDomain.AllCompzeAssemblies()
                      .Where(IsTestAssembly)
                      .SelectMany(assembly => assembly.GetTypes())
                      .Where(type => isIncluded(type) && !IsThreadPoolHoldType(type))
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
