using System.Reflection.Metadata;
using System.Security.Cryptography;
using System.Text;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;

class TeventTypeClosure
{
   internal Guid Id { get; }

   ///<summary>Contains a constructed generic type as the ids of its definition and its type arguments,<br/>
   /// and an array as the id of its element type.</summary>
   internal IReadOnlySet<string> TypeIds { get; }

   internal TeventTypeClosure(IEnumerable<string> typeIds)
   {
      TypeIds = typeIds.SelectMany(GetParts).ToHashSet(StringComparer.Ordinal);
      Id = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', TypeIds.Order(StringComparer.Ordinal)))).AsSpan(0, 16));
   }

   internal bool CanBeMatchedByAny(IEnumerable<string> advertisedTypeIds, ITypeMap typeMap)
   {
      var closure = TypeIds.Select(ToCurrentId).ToHashSet(StringComparer.Ordinal);
      return advertisedTypeIds.Any(advertised => GetParts(ToCurrentId(advertised)).Select(ToCurrentId).All(closure.Contains));

      string ToCurrentId(string typeId) => typeMap.TryGetId(typeId, out var current) ? current.CanonicalString : typeId;
   }

   static readonly TypeNameParseOptions NoLimit = new() { MaxNodes = int.MaxValue };

   static IEnumerable<string> GetParts(string typeId) => GetParts(TypeName.Parse(typeId, NoLimit));

   static IEnumerable<string> GetParts(TypeName type) =>
      type.IsArray
         ? GetParts(type.GetElementType())
         : type.IsConstructedGenericType
            ? [Format(type.GetGenericTypeDefinition()), ..type.GetGenericArguments().SelectMany(GetParts)]
            : [Format(type)];

   static string Format(TypeName type) => $"{type.FullName}, {type.AssemblyName?.Name}";
}
