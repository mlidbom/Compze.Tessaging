using System.Reflection;
using System.Runtime.CompilerServices;
using Compze.Must;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.Threading.Tasks;
using Compze.xUnitBDD;

namespace Compze.Tessaging.Tests.CodePolicies;

public static class AwaitThroughCafPolicy
{
   [XF] public static void No_library_calls_a_ConfigureAwait_that_caf_replaces()
   {
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();
      FindConfigureAwaitCallsReplacedByCaf(AppDomain.CurrentDomain.AllCompzeLibraryTypes()).Must().SequenceEqual([]);
   }

   [XF] public static void It_finds_each_call_to_a_ConfigureAwait_that_caf_replaces_in_any_member_whether_awaited_or_not()
   {
      var member = typeof(ConfigureAwaitCallSamples).FullName;
      FindConfigureAwaitCallsReplacedByCaf(typeof(ConfigureAwaitCallSamples).GetSelfAndNestedTypes())
        .Must().SequenceEqual([
            $"{member}.{nameof(ConfigureAwaitCallSamples.AwaitTaskConfiguredWithOptions)} calls Task.ConfigureAwait(ConfigureAwaitOptions)",
            $"{member}.{nameof(ConfigureAwaitCallSamples.AwaitTaskConfiguredWithOptionsAndResult)} calls Task<Int32>.ConfigureAwait(ConfigureAwaitOptions)",
            $"{member}.{nameof(ConfigureAwaitCallSamples.AwaitTaskFromAsyncMethod)} calls Task.ConfigureAwait(Boolean)",
            $"{member}.{nameof(ConfigureAwaitCallSamples.AwaitValueTask)} calls ValueTask.ConfigureAwait(Boolean)",
            $"{member}.{nameof(ConfigureAwaitCallSamples.AwaitValueTaskWithResult)} calls ValueTask<Int32>.ConfigureAwait(Boolean)",
            $"{member}.{nameof(ConfigureAwaitCallSamples.AwaitWithinLambda)} calls Task.ConfigureAwait(Boolean)",
            $"{member}.{nameof(ConfigureAwaitCallSamples.AwaitWithinLocalFunction)} calls Task.ConfigureAwait(Boolean)",
            $"{member}.{nameof(ConfigureAwaitCallSamples.DisposeWithAwaitUsing)} calls TaskAsyncEnumerableExtensions.ConfigureAwait(IAsyncDisposable, Boolean)",
            $"{member}.{nameof(ConfigureAwaitCallSamples.EnumerateWithAwaitForeach)} calls TaskAsyncEnumerableExtensions.ConfigureAwait(IAsyncEnumerable<Int32>, Boolean)",
            $"{member}.{nameof(ConfigureAwaitCallSamples.EnumerateWithAwaitForeachAndCancellation)} calls ConfiguredCancelableAsyncEnumerable<Int32>.ConfigureAwait(Boolean)",
            $"{member}.{nameof(ConfigureAwaitCallSamples.ReturnUnawaitedConfiguredTask)} calls Task.ConfigureAwait(Boolean)"
         ]);
   }

   static readonly IReadOnlySet<Type> CafAwaitableTypes = new HashSet<Type>
   {
      typeof(ThreadPoolResumingTaskAwaitable),
      typeof(ThreadPoolResumingTaskAwaitable<>),
      typeof(ThreadPoolResumingValueTaskAwaitable),
      typeof(ThreadPoolResumingValueTaskAwaitable<>),
      typeof(ThreadPoolResumingAsyncEnumerable<>)
   };

   static bool IsCafAwaitable(Type type) => CafAwaitableTypes.Contains(type);

   static readonly IReadOnlySet<Type> ConfigureAwaitDeclaringTypes = new HashSet<Type>
   {
      typeof(Task), typeof(Task<>), typeof(ValueTask), typeof(ValueTask<>), typeof(ConfiguredCancelableAsyncEnumerable<>), typeof(TaskAsyncEnumerableExtensions)
   };

   const BindingFlags AllDeclaredMembers = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

   static List<string> FindConfigureAwaitCallsReplacedByCaf(IEnumerable<Type> types) =>
   [
      .. types.Where(type => !IsCafAwaitable(type))
              .SelectMany(type => type.GetMethods(AllDeclaredMembers).Concat<MethodBase>(type.GetConstructors(AllDeclaredMembers)))
              .SelectMany(method => method.GetCalledMethods()
                                          .Where(IsConfigureAwaitReplacedByCaf)
                                          .Select(configureAwait => $"{method.GetSourceMemberFullName()} calls {configureAwait.ReadableSignature()}"))
              .Distinct()
              .Order(StringComparer.Ordinal)
   ];

   static bool IsConfigureAwaitReplacedByCaf(MethodBase method) =>
      method.Name == nameof(Task.ConfigureAwait) && ConfigureAwaitDeclaringTypes.Contains(GetGenericTypeDefinitionOrSelf(method.DeclaringType!));

   static Type GetGenericTypeDefinitionOrSelf(Type type) => type.IsGenericType ? type.GetGenericTypeDefinition() : type;

   static class ConfigureAwaitCallSamples
   {
      internal static async Task AwaitTaskFromAsyncMethod() => await YieldAsync().ConfigureAwait(false);

      internal static async Task AwaitTaskConfiguredWithOptions() => await YieldAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

      internal static async Task<int> AwaitTaskConfiguredWithOptionsAndResult() => await Task.FromResult(1).ConfigureAwait(ConfigureAwaitOptions.None);

      internal static async Task AwaitValueTask() => await ValueTask.CompletedTask.ConfigureAwait(false);

      internal static async Task<int> AwaitValueTaskWithResult() => await ValueTask.FromResult(1).ConfigureAwait(false);

      internal static Func<Task> AwaitWithinLambda() => async () => await YieldAsync().ConfigureAwait(false);

      internal static Task AwaitWithinLocalFunction()
      {
         return AwaitTaskAsync();

         static async Task AwaitTaskAsync() => await YieldAsync().ConfigureAwait(false);
      }

      internal static async Task DisposeWithAwaitUsing()
      {
         await using var stream = new MemoryStream().ConfigureAwait(false);
      }

      internal static async Task EnumerateWithAwaitForeach()
      {
         await foreach(var _ in YieldNumberAsync().ConfigureAwait(false)) {}
      }

      internal static async Task EnumerateWithAwaitForeachAndCancellation(CancellationToken cancellation)
      {
         await foreach(var _ in YieldNumberAsync().WithCancellation(cancellation).ConfigureAwait(false)) {}
      }

      internal static ConfiguredTaskAwaitable ReturnUnawaitedConfiguredTask() => YieldAsync().ConfigureAwait(false);

      static async Task YieldAsync() => await Task.Yield();

      static async IAsyncEnumerable<int> YieldNumberAsync()
      {
         await Task.Yield();
         yield return 1;
      }
   }
}
