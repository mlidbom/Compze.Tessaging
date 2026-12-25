using System.Runtime.CompilerServices;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.SystemBX;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.Must;
using Compze.xUnitBDD;

namespace Compze.Tessaging.Tests.CodePolicies;

public static partial class NamespaceVisibilityPolicy
{
   [XF] public static void Public_types_never_live_in__internal_or__private_namespaces()
   {
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();

      var violations = AppDomain.CurrentDomain.AllCompzeLibraryTypes()
                                .Where(type => type.IsVisible && HasNonPublicSection(type.Namespace))
                                .Select(type => type.FullName!)
                                .Order(StringComparer.Ordinal)
                                .ToList();

      violations.Must().SequenceEqual(KnownViolations.PublicTypesInInternalOrPrivateNamespaces);
   }

   [XF] public static void Internal_top_level_types_always_live_in__internal_or__private_namespaces()
   {
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();

      var violatingNamespaces = AppDomain.CurrentDomain.AllCompzeLibraryTypes()
                                         .Where(type => type is { IsNested: false, IsPublic: false }
                                                     && !type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)
                                                     && type.Namespace?.StartsWithOrdinal("Compze") == true
                                                     && !HasNonPublicSection(type.Namespace))
                                         .Select(type => type.GetFullNameCompilable())
                                         .Distinct()
                                         .Order(StringComparer.Ordinal)
                                         .ToList();

      violatingNamespaces.Must().SequenceEqual(KnownViolations.InternalTopLevelTypesOutsideInternalOrPrivateSections);
   }

   [XF] public static void No_namespace_contains_a_Public_section()
   {
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();

      var violations = AppDomain.CurrentDomain.AllCompzeTypes()
                                .Where(type => type.Namespace?.Split('.').Contains("Public") == true)
                                .Select(type => type.Namespace!)
                                .Distinct()
                                .Order(StringComparer.Ordinal)
                                .ToList();

      violations.Must().SequenceEqual(Array.Empty<string>());
   }

   static bool HasNonPublicSection(string? @namespace) =>
      @namespace?.Split('.').Any(section => section is "_internal" or "_private") == true;
}
