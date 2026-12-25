using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Compze.Tests.Infrastructure.ConsumerProjects;

public sealed class AnalyzerAssembly
{
   readonly string _path;

   public AnalyzerAssembly(string path) => _path = path;

   public static AnalyzerAssembly FromTestOutput(string fileName) => new(Path.Combine(AppContext.BaseDirectory, fileName));

   public IReadOnlyList<DiagnosticAnalyzer> LoadAnalyzers() =>
      new AnalyzerFileReference(_path, new InProcessAnalyzerAssemblyLoader()).GetAnalyzers(LanguageNames.CSharp);

   internal IReadOnlyList<CodeFixProvider> LoadCodeFixes() =>
      [..Assembly.LoadFrom(_path).GetTypes()
                 .Where(it => it.GetCustomAttribute<ExportCodeFixProviderAttribute>() is not null)
                 .Select(it => (CodeFixProvider)Activator.CreateInstance(it)!)];

   sealed class InProcessAnalyzerAssemblyLoader : IAnalyzerAssemblyLoader
   {
      public void AddDependencyLocation(string fullPath) {}
      public Assembly LoadFromPath(string fullPath) => Assembly.LoadFrom(fullPath);
   }
}
