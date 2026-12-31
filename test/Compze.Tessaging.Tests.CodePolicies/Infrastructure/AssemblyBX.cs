using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Compze.Tessaging.Tests.CodePolicies.Infrastructure;

static class AssemblyBX
{
   extension(Assembly @this)
   {
      ///<summary>The top-level types of other assemblies that this assembly's compiled code refers to. A reference to a nested type counts as<br/>
      /// one to the top-level type that contains it.</summary>
      public IEnumerable<(string DeclaringAssembly, string Namespace, string Name)> GetReferencedTopLevelTypes()
      {
         using var peReader = new PEReader(File.OpenRead(@this.Location));
         var metadata = peReader.GetMetadataReader();
         foreach(var handle in metadata.TypeReferences)
         {
            var type = GetTopLevelType(metadata, handle);
            if(type.ResolutionScope.Kind != HandleKind.AssemblyReference) continue;

            var declaringAssembly = metadata.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope);
            yield return (metadata.GetString(declaringAssembly.Name), metadata.GetString(type.Namespace), metadata.GetString(type.Name));
         }
      }
   }

   static TypeReference GetTopLevelType(MetadataReader metadata, TypeReferenceHandle handle)
   {
      var type = metadata.GetTypeReference(handle);
      while(type.ResolutionScope.Kind == HandleKind.TypeReference)
         type = metadata.GetTypeReference((TypeReferenceHandle)type.ResolutionScope);
      return type;
   }
}
