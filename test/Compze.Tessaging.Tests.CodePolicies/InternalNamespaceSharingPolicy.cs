using System.Runtime.CompilerServices;
using Compze.Must;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.xUnitBDD;

namespace Compze.Tessaging.Tests.CodePolicies;

///<summary>Checks the one rule on <c>_internal</c> and <c>_private</c> namespaces that Compze.CodePolicies.Analyzers can't, because an<br/>
/// analyzer sees one csproj at a time: a type that no other library uses belongs in a <c>_private</c> namespace.</summary>
///<remarks>A use by a test csproj doesn't count, not even by one that tests internals.</remarks>
public static class InternalNamespaceSharingPolicy
{
   ///<summary>Types that belong in an <c>_internal</c> namespace although no metadata shows it. The compiler replaces a constant, such as an<br/>
   /// enum's member, by its value, so a library that uses only constants of a type has no reference to the type in its metadata.</summary>
   static readonly IReadOnlyList<string> TypesOfWhichOtherLibrariesUseOnlyConstants =
   [
      "Compze.Tessaging._internal.SqlLayer.InboxTessageStatus" // The SQL layers of the three databases write its members into their SQL.
   ];

   [XF] public static void Every_type_in_an__internal_namespace_is_referenced_by_another_library()
   {
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();

      var typesReferencedByAnotherLibrary = AppDomain.CurrentDomain.AllCompzeLibraryAssemblies()
                                                     .SelectMany(library => library.GetReferencedTopLevelTypes())
                                                     .ToHashSet();

      var typesWithoutReference = AppDomain.CurrentDomain.AllCompzeLibraryTypes()
                                           .Where(type => IsHandwrittenTopLevelType(type) && IsInInternalNamespace(type) && !IsReferencedByAnotherLibrary(type))
                                           .Select(type => type.FullName!)
                                           .Order(StringComparer.Ordinal)
                                           .ToList();

      typesWithoutReference.Must().SequenceEqual(TypesOfWhichOtherLibrariesUseOnlyConstants);

      bool IsReferencedByAnotherLibrary(Type type) => typesReferencedByAnotherLibrary.Contains((type.Assembly.GetName().Name!, type.Namespace!, type.Name));
   }

   static bool IsHandwrittenTopLevelType(Type type) => !type.IsNested && !type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false);

   static bool IsInInternalNamespace(Type type) => type.Namespace?.Split('.').Contains("_internal") == true;
}
