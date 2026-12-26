using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using Compze.SystemBX;
using Compze.Tessaging.Tests.CodePolicies.Infrastructure;
using Compze.Must;
using Compze.xUnitBDD;

namespace Compze.Tessaging.Tests.CodePolicies;

public static class PrivateNamespaceIsolationPolicy
{
   [XF] public static void No_library_references_a_type_in_another_assemblys__private_namespace()
   {
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();

      var violations = AppDomain.CurrentDomain.AllCompzeAssemblies()
                      .Where(assembly => !CompzeRepository.IsWhiteBoxTestProject(assembly.GetName().Name!))
                      .SelectMany(assembly => GetExternalCompzeTypeReferences(assembly)
                                             .Where(reference => reference.Namespace.Split('.').Contains("_private"))
                                             .Select(reference => $"{assembly.GetName().Name} -> {reference.Namespace}.{reference.Name}"))
                      .Distinct()
                      .Order(StringComparer.Ordinal)
                      .ToList();

      violations.Must().SequenceEqual(Array.Empty<string>());
   }

   [XF] public static void Every_type_in_an__internal_namespace_is_referenced_by_another_library()
   {
      CompzeAssemblyLoader.EnsureAllCompzeAssembliesAreLoaded();

      var foreignReferencedTypes = AppDomain.CurrentDomain.AllCompzeLibraryAssemblies()
                                  .SelectMany(GetExternalCompzeTypeReferences)
                                  .ToHashSet();

      var violations = AppDomain.CurrentDomain.AllCompzeLibraryTypes()
                      .Where(type => type is { IsNested: false }
                                  && !type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)
                                  && type.Namespace?.Split('.').Contains("_internal") == true
                                  && !foreignReferencedTypes.Contains((type.Assembly.GetName().Name!, type.Namespace!, type.Name)))
                      .Select(type => type.FullName!)
                      .Order(StringComparer.Ordinal)
                      .ToList();

      violations.Must().SequenceEqual(Array.Empty<string>());
   }

   static IEnumerable<(string DeclaringAssembly, string Namespace, string Name)> GetExternalCompzeTypeReferences(Assembly assembly)
   {
      using var peReader = new PEReader(File.OpenRead(assembly.Location));
      var metadata = peReader.GetMetadataReader();
      foreach(var handle in metadata.TypeReferences)
      {
         var typeReference = metadata.GetTypeReference(handle);
         while(typeReference.ResolutionScope.Kind == HandleKind.TypeReference) // the metadata has a nested type's namespace only on its outermost declaring type
            typeReference = metadata.GetTypeReference((TypeReferenceHandle)typeReference.ResolutionScope);
         if(typeReference.ResolutionScope.Kind != HandleKind.AssemblyReference) continue;

         var declaringAssembly = metadata.GetString(metadata.GetAssemblyReference((AssemblyReferenceHandle)typeReference.ResolutionScope).Name);
         if(!declaringAssembly.StartsWithOrdinal("Compze")) continue;

         yield return (declaringAssembly, metadata.GetString(typeReference.Namespace), metadata.GetString(typeReference.Name));
      }
   }
}
