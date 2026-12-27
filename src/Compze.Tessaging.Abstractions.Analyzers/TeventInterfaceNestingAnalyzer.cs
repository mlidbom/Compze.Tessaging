using System.Collections.Immutable;
using System.Linq;
using Compze.Tessaging.Abstractions.Analyzers._private;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Compze.Tessaging.Abstractions.Analyzers;

///<summary>Warns when a tevent interface is nested in a type that is not a tevent interface, and when an interface<br/>
/// that is not a tevent is nested in a tevent interface.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TeventInterfaceNestingAnalyzer : DiagnosticAnalyzer
{
   const string Category = "Design";
   const string TessageTypesPageUrl = "https://compze.net/docs/tessaging/tessage-types.html";

   static readonly DiagnosticDescriptor InvalidTeventInterfaceContainer = Warning(
      "CompzeTeventive0013",
      "A tevent interface is nested in a type that is not a tevent interface",
      "'{0}' is a tevent interface, but it is nested in '{1}', which is not a tevent interface. Nest a tevent interface only in the tevent interface that it extends. If '{0}' is a kind of another tevent, nest it in that tevent's interface, and make it extend that interface. If '{0}' is the root of a tevent hierarchy, declare it in a namespace, not in '{1}'.");

   static readonly DiagnosticDescriptor NestedNonTeventInterface = Warning(
      "CompzeTeventive0014",
      "An interface that is not a tevent interface is nested in a tevent interface",
      "'{0}' is nested in the tevent interface '{1}', but it is not a tevent interface. Nest only tevent interfaces that extend '{1}' in '{1}'. If '{0}' represents what several tevents of '{1}' have in common, make it extend '{1}', nest those tevents in it, and make them extend it. A subscriber to '{0}' then receives all of them. Otherwise, move '{0}' out of '{1}'.");

   ///<inheritdoc/>
   public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [InvalidTeventInterfaceContainer, NestedNonTeventInterface];

   ///<inheritdoc/>
   public override void Initialize(AnalysisContext context)
   {
      context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
      context.EnableConcurrentExecution();
      context.RegisterCompilationStartAction(compilation =>
      {
         if(TeventHierarchies.FromCompilation(compilation.Compilation) is not {} hierarchies) return;
         compilation.RegisterSymbolAction(type => Check(type, hierarchies), SymbolKind.NamedType);
      });
   }

   static void Check(SymbolAnalysisContext context, TeventHierarchies hierarchies)
   {
      var type = (INamedTypeSymbol)context.Symbol;
      if(type.TypeKind != TypeKind.Interface || type.ContainingType is not {} container) return;

      var isTevent = hierarchies.IsTeventInterface(type);
      var isNestedInTeventInterface = hierarchies.IsTeventInterface(container);
      if(isTevent && !isNestedInTeventInterface)
         context.ReportDiagnostic(Diagnostic.Create(InvalidTeventInterfaceContainer, type.Locations[0], Display(type), Display(container)));
      else if(!isTevent && isNestedInTeventInterface)
         context.ReportDiagnostic(Diagnostic.Create(NestedNonTeventInterface, type.Locations[0], Display(type), Display(container)));
   }

   static string Display(ISymbol symbol) => symbol.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat);

   static DiagnosticDescriptor Warning(string id, string title, string message) =>
      new(id,
          title,
          message,
          Category,
          DiagnosticSeverity.Warning,
          isEnabledByDefault: true,
          helpLinkUri: $"{TessageTypesPageUrl}#{id}");
}
