using System.Linq;
using Microsoft.CodeAnalysis;

namespace Compze.Tessaging.Abstractions.Analyzers._private;

sealed class TeventHierarchies
{
   readonly INamedTypeSymbol _teventInterface;

   TeventHierarchies(INamedTypeSymbol teventInterface) => _teventInterface = teventInterface;

   internal static TeventHierarchies? FromCompilation(Compilation compilation) =>
      compilation.GetTypeByMetadataName("Compze.Tessaging.TessageTypes.ITevent") is {} teventInterface ? new TeventHierarchies(teventInterface) : null;

   internal bool IsNestedHierarchyLevel(INamedTypeSymbol type) =>
      type.ContainingType is { TypeKind: TypeKind.Interface } container
      && IsTevent(container)
      && IsSubinterface(type, container);

   internal bool IsTeventInterface(INamedTypeSymbol type) => type.TypeKind == TypeKind.Interface && IsTevent(type);

   internal bool IsTeventClass(INamedTypeSymbol type) => type.TypeKind == TypeKind.Class && IsTevent(type);

   bool IsTevent(INamedTypeSymbol type) =>
      SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, _teventInterface)
      || type.AllInterfaces.Any(it => SymbolEqualityComparer.Default.Equals(it.OriginalDefinition, _teventInterface));

   static bool IsSubinterface(INamedTypeSymbol type, INamedTypeSymbol level) =>
      type.TypeKind == TypeKind.Interface
      && type.AllInterfaces.Any(it => SymbolEqualityComparer.Default.Equals(it.OriginalDefinition, level.OriginalDefinition));
}
