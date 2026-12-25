using System.Data;
using System.Reflection;
using Compze.Must;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.xUnitBDD;
using Npgsql;

namespace Compze.Tessaging.Tests.CodePolicies;

public static class NpgsqlCommandExecuteReaderPolicy
{
   static readonly MethodInfo NpgsqlExecuteReaderMethod = typeof(NpgsqlCommand).GetMethod(nameof(NpgsqlCommand.ExecuteReader), [typeof(CommandBehavior)])!;

   const BindingFlags AllDeclaredMembers = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

   [XF] public static void No_library_calls_NpgsqlCommands_own_ExecuteReader()
   {
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();
      AppDomain.CurrentDomain.AllCompzeLibraryTypes()
               .SelectMany(type => type.GetMethods(AllDeclaredMembers).Concat<MethodBase>(type.GetConstructors(AllDeclaredMembers)))
               .Where(method => method.GetCalledMethods().Contains(NpgsqlExecuteReaderMethod))
               .Select(method => $"{method.GetSourceMemberFullName()} calls NpgsqlCommand.ExecuteReader(CommandBehavior)")
               .Distinct()
               .Order(StringComparer.Ordinal)
               .Must().SequenceEqual([]);
   }
}
