using System.Data.Common;
using System.Reflection;
using Compze.Must;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.xUnitBDD;

namespace Compze.Tessaging.Tests.CodePolicies;

public static class DirectReaderExecutionPolicy
{
   [XF] public static void No_library_executes_a_reader_outside_the_reading_operation()
   {
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();
      FindReaderExecutions(AppDomain.CurrentDomain.AllCompzeLibraryTypes())
        .Select(execution => execution.ToString())
        .Must().SequenceEqual([]);
   }

   [XF] public static void It_finds_each_execution_of_a_reader_in_any_member()
   {
      var member = typeof(ReaderExecutionSamples).FullName;
      FindReaderExecutions(typeof(ReaderExecutionSamples).GetSelfAndNestedTypes())
        .Select(execution => execution.ToString())
        .Must().SequenceEqual([
            $"{member}.{nameof(ReaderExecutionSamples.ExecuteReaderAsync)} calls DbCommand.ExecuteReaderAsync(CancellationToken)",
            $"{member}.{nameof(ReaderExecutionSamples.ExecuteReaderInLambda)} calls DbCommand.ExecuteReader(CommandBehavior)",
            $"{member}.{nameof(ReaderExecutionSamples.ExecuteReaderInLocalFunction)} calls DbCommand.ExecuteReader()",
            $"{member}.{nameof(ReaderExecutionSamples.ExecuteReaderWithDriverCommand)} calls SqlCommand.ExecuteReader()"
         ]);
   }

   static readonly IReadOnlySet<string> ReaderExecutionMethodNames = new HashSet<string>(StringComparer.Ordinal)
   {
      nameof(DbCommand.ExecuteReader), nameof(DbCommand.ExecuteReaderAsync), "ExecuteDbDataReader", "ExecuteDbDataReaderAsync", "BeginExecuteReader"
   };

   const BindingFlags AllDeclaredMembers = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

   static List<ReaderExecution> FindReaderExecutions(IEnumerable<Type> types) =>
   [
      .. types.SelectMany(type => type.GetMethods(AllDeclaredMembers).Concat<MethodBase>(type.GetConstructors(AllDeclaredMembers)))
              .SelectMany(method => method.GetCalledMethods()
                                          .Where(IsReaderExecutionMethod)
                                          .Select(execution => new ReaderExecution(method.GetSourceMemberFullName(), execution.ReadableSignature())))
              .DistinctBy(execution => execution.ToString())
              .OrderBy(execution => execution.ToString(), StringComparer.Ordinal)
   ];

   static bool IsReaderExecutionMethod(MethodBase method) =>
      ReaderExecutionMethodNames.Contains(method.Name) && method.DeclaringType!.IsAssignableTo(typeof(DbCommand));

   sealed class ReaderExecution(string sourceMember, string execution)
   {
      internal string SourceMember { get; } = sourceMember;
      string Execution { get; } = execution;
      public override string ToString() => $"{SourceMember} calls {Execution}";
   }

   static class ReaderExecutionSamples
   {
      internal static async Task ExecuteReaderAsync(DbCommand command) => await (await command.ExecuteReaderAsync(CancellationToken.None)).DisposeAsync();

      internal static Func<DbDataReader> ExecuteReaderInLambda(DbCommand command) => () => command.ExecuteReader(System.Data.CommandBehavior.SequentialAccess);

      internal static DbDataReader ExecuteReaderInLocalFunction(DbCommand command)
      {
         return ExecuteReader();

         DbDataReader ExecuteReader() => command.ExecuteReader();
      }

      internal static DbDataReader ExecuteReaderWithDriverCommand(Microsoft.Data.SqlClient.SqlCommand command) => command.ExecuteReader();
   }
}
