using System.Reflection;
using Compze.Must;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.xUnitBDD;

namespace Compze.Tessaging.Tests.CodePolicies;

public static class SynchronousWaitCancellationPolicy
{
   [XF] public static void No_library_calls_a_synchronous_wait_that_can_miss_its_cancellation()
   {
      //todo: dotnet/runtime#129083 moved ManualResetEventSlim.Wait's check of its CancellationToken out of the lock it waits under, in .NET 11.
      //   Once a .NET release fixes it, this policy goes, and so can Compze.Threading's SynchronousWaitBX.
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();
      FindWaitsAtRiskOfMissedCancellation(AppDomain.CurrentDomain.AllCompzeLibraryTypes()).Must().SequenceEqual([]);
   }

   [XF] public static void It_finds_each_call_to_a_synchronous_wait_that_can_miss_its_cancellation()
   {
      var member = typeof(SynchronousWaitSamples).FullName;
      FindWaitsAtRiskOfMissedCancellation(typeof(SynchronousWaitSamples).GetSelfAndNestedTypes())
        .Must().SequenceEqual([
            $"{member}.{nameof(SynchronousWaitSamples.SignalAndWaitAtBarrier)} calls Barrier.SignalAndWait(CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.SignalAndWaitAtBarrier)} calls Barrier.SignalAndWait(Int32, CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.SignalAndWaitAtBarrier)} calls Barrier.SignalAndWait(TimeSpan, CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.WaitForAllTasks)} calls Task.WaitAll(IEnumerable<Task>, CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.WaitForAllTasks)} calls Task.WaitAll(Task[], CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.WaitForAllTasks)} calls Task.WaitAll(Task[], Int32, CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.WaitForAnyTask)} calls Task.WaitAny(Task[], CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.WaitForAnyTask)} calls Task.WaitAny(Task[], Int32, CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.WaitForCountdownEvent)} calls CountdownEvent.Wait(CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.WaitForCountdownEvent)} calls CountdownEvent.Wait(Int32, CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.WaitForCountdownEvent)} calls CountdownEvent.Wait(TimeSpan, CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.WaitForManualResetEventSlim)} calls ManualResetEventSlim.Wait(CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.WaitForManualResetEventSlim)} calls ManualResetEventSlim.Wait(Int32, CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.WaitForManualResetEventSlim)} calls ManualResetEventSlim.Wait(TimeSpan, CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.WaitForTask)} calls Task.Wait(CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.WaitForTask)} calls Task.Wait(Int32, CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.WaitForTask)} calls Task.Wait(TimeSpan, CancellationToken)",
            $"{member}.{nameof(SynchronousWaitSamples.WaitForTaskResultInLambda)} calls Task.Wait(CancellationToken)"
         ]);
   }

   static readonly IReadOnlyList<(Type Type, string Wait)> ManualResetEventSlimBasedWaits =
   [
      (typeof(ManualResetEventSlim), nameof(ManualResetEventSlim.Wait)),
      (typeof(Task), nameof(Task.Wait)),
      (typeof(Task), nameof(Task.WaitAll)),
      (typeof(Task), nameof(Task.WaitAny)),
      (typeof(CountdownEvent), nameof(CountdownEvent.Wait)),
      (typeof(Barrier), nameof(Barrier.SignalAndWait))
   ];

   static readonly IReadOnlySet<MethodInfo> MissedCancellationOverloads =
      ManualResetEventSlimBasedWaits.SelectMany(it => it.Type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
                                                           .Where(method => method.Name == it.Wait && method.GetParameters().Any(parameter => parameter.ParameterType == typeof(CancellationToken))))
                                       .ToHashSet();

   const BindingFlags AllDeclaredMembers = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

   static List<string> FindWaitsAtRiskOfMissedCancellation(IEnumerable<Type> types) =>
   [
      .. types.SelectMany(type => type.GetMethods(AllDeclaredMembers).Concat<MethodBase>(type.GetConstructors(AllDeclaredMembers)))
              .SelectMany(method => method.GetCalledMethods()
                                          .OfType<MethodInfo>()
                                          .Where(MissedCancellationOverloads.Contains)
                                          .Select(wait => $"{method.GetSourceMemberFullName()} calls {wait.ReadableSignature()}"))
              .Distinct()
              .Order(StringComparer.Ordinal)
   ];

#pragma warning disable VSTHRD002 //rationale:violation-approved:Magnus-2026-12-05: This code exists to call each synchronous wait the policy forbids, Task's among them, so that the policy's own test finds them; it never runs.
   static class SynchronousWaitSamples
   {
      internal static void WaitForManualResetEventSlim(ManualResetEventSlim manualResetEvent, CancellationToken cancellationToken)
      {
         manualResetEvent.Wait(cancellationToken);
         manualResetEvent.Wait(1, cancellationToken);
         manualResetEvent.Wait(TimeSpan.Zero, cancellationToken);
      }

      internal static void WaitForTask(Task task, CancellationToken cancellationToken)
      {
         task.Wait(cancellationToken);
         task.Wait(1, cancellationToken);
         task.Wait(TimeSpan.Zero, cancellationToken);
      }

      internal static void WaitForAllTasks(Task[] tasks, CancellationToken cancellationToken)
      {
         Task.WaitAll(tasks, cancellationToken);
         Task.WaitAll(tasks, 1, cancellationToken);
         Task.WaitAll(tasks.AsEnumerable(), cancellationToken);
      }

      internal static void WaitForAnyTask(Task[] tasks, CancellationToken cancellationToken)
      {
         Task.WaitAny(tasks, cancellationToken);
         Task.WaitAny(tasks, 1, cancellationToken);
      }

      internal static void WaitForCountdownEvent(CountdownEvent countdownEvent, CancellationToken cancellationToken)
      {
         countdownEvent.Wait(cancellationToken);
         countdownEvent.Wait(1, cancellationToken);
         countdownEvent.Wait(TimeSpan.Zero, cancellationToken);
      }

      internal static void SignalAndWaitAtBarrier(Barrier barrier, CancellationToken cancellationToken)
      {
         barrier.SignalAndWait(cancellationToken);
         barrier.SignalAndWait(1, cancellationToken);
         barrier.SignalAndWait(TimeSpan.Zero, cancellationToken);
      }

      internal static Action WaitForTaskResultInLambda(Task<int> task, CancellationToken cancellationToken) => () => task.Wait(cancellationToken);
   }
#pragma warning restore VSTHRD002
}
