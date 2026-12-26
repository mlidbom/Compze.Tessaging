using System.Collections.Immutable;
using Compze.Tessaging.Abstractions.Analyzers._private;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Compze.Tessaging.Abstractions.Analyzers;

///<summary>
/// <para>Suppresses warnings of the .NET SDK for tevent types that are declared as Compze recommends:</para>
/// <list type="bullet">
/// <item><description>CA1040 (avoid empty interfaces) for tevent interfaces.</description></item>
/// <item><description>CA1715 (interface names should start with I) for a tevent interface that is nested<br/>
/// in the tevent interface it extends.</description></item>
/// <item><description>CA1034 (nested types should not be visible) for such an interface, and for a<br/>
/// tevent class that is nested in the tevent class it derives from.</description></item>
/// </list>
///</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TeventWarningSuppressor : DiagnosticSuppressor
{
   const string EmptyInterface = "CA1040";
   const string MissingInterfacePrefix = "CA1715";
   const string VisibleNestedType = "CA1034";

   //CompzeTeventive1007 is the next free id: Compze.Teventive's package has 1003 and 1005.
   static readonly SuppressionDescriptor OptionalInterfacePrefix = new(
      "CompzeTeventive1001",
      MissingInterfacePrefix,
      "The name of a tevent interface that is nested in the tevent interface it extends does not need the prefix I. Its full name, such as IUserTevent.Profile.Renamed, shows that it is a tevent interface.");

   static readonly SuppressionDescriptor NestedTeventInterface = new(
      "CompzeTeventive1002",
      VisibleNestedType,
      "A tevent interface is nested in the tevent interface it extends, so that all tevents of a hierarchy are declared in one place.");

   static readonly SuppressionDescriptor NestedTeventClass = new(
      "CompzeTeventive1004",
      VisibleNestedType,
      "Tevent classes are nested in the same way as the interfaces of their tevent hierarchy: each class is nested in the tevent class it derives from.");

   static readonly SuppressionDescriptor TeventInterfaceWithoutMembers = new(
      "CompzeTeventive1006",
      EmptyInterface,
      "A tevent interface does not need members. Its type identifies what happened, and subscribers subscribe to that type, so an attribute cannot replace it.");

   ///<inheritdoc/>
   public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions { get; } =
      [OptionalInterfacePrefix, NestedTeventInterface, NestedTeventClass, TeventInterfaceWithoutMembers];

   ///<inheritdoc/>
   public override void ReportSuppressions(SuppressionAnalysisContext context)
   {
      if(TeventHierarchies.FromCompilation(context.Compilation) is not {} hierarchies) return;

      foreach(var warning in context.ReportedDiagnostics)
      {
         if(FindDeclaredType(warning, context) is not {} type) continue;

         if(FindSuppression(warning, type, hierarchies) is {} suppression) context.ReportSuppression(Suppression.Create(suppression, warning));
      }
   }

   static SuppressionDescriptor? FindSuppression(Diagnostic warning, INamedTypeSymbol type, TeventHierarchies hierarchies) => warning.Id switch
   {
      EmptyInterface when hierarchies.IsTeventInterface(type) => TeventInterfaceWithoutMembers,
      MissingInterfacePrefix when hierarchies.IsNestedHierarchyLevel(type) => OptionalInterfacePrefix,
      VisibleNestedType when hierarchies.IsNestedHierarchyLevel(type) => NestedTeventInterface,
      VisibleNestedType when IsNestedInBaseTeventClass(type, hierarchies) => NestedTeventClass,
      _ => null
   };

   static bool IsNestedInBaseTeventClass(INamedTypeSymbol type, TeventHierarchies hierarchies) =>
      type.ContainingType is {} teventClass
      && hierarchies.IsTeventClass(teventClass)
      && DerivesFrom(type, teventClass);

   static bool DerivesFrom(INamedTypeSymbol type, INamedTypeSymbol baseClass)
   {
      for(var baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
      {
         if(SymbolEqualityComparer.Default.Equals(baseType.OriginalDefinition, baseClass.OriginalDefinition)) return true;
      }
      return false;
   }

   static INamedTypeSymbol? FindDeclaredType(Diagnostic warning, SuppressionAnalysisContext context)
   {
      if(warning.Location.SourceTree is not {} tree) return null;
      var node = tree.GetRoot(context.CancellationToken).FindNode(warning.Location.SourceSpan, getInnermostNodeForTie: true);
      return node is BaseTypeDeclarationSyntax declaration
                ? context.GetSemanticModel(tree).GetDeclaredSymbol(declaration, context.CancellationToken) as INamedTypeSymbol
                : null;
   }
}
