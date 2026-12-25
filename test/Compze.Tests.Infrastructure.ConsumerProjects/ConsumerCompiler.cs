using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using Compze.Must;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace Compze.Tests.Infrastructure.ConsumerProjects;

public sealed class ConsumerCompiler
{
   //refactor: This compiles a consumer's code much as ConsumerProject does. Let ConsumerProject do it for these specifications too: it
   //   lacks the SDK's warnings, and a way to report the suppressed ones.
   const string AnalyzerExceptionDiagnosticId = "AD0001";
   static readonly ImmutableArray<string> RelevantSdkWarningIds = ["CA1040", "CA1715", "CA1034", "CA1812"];
   static readonly Lazy<ImmutableArray<DiagnosticAnalyzer>> SdkAnalyzers = new(LoadSdkAnalyzers);

   readonly string _imports;
   readonly ImmutableArray<MetadataReference> _references;
   readonly Lazy<ImmutableArray<DiagnosticAnalyzer>> _packageAnalyzers;
   readonly CSharpCompilationOptions _options;

   public ConsumerCompiler(string imports, IEnumerable<Assembly> assemblies, IEnumerable<AnalyzerAssembly> analyzerAssemblies, params string[] disabledWarningIds)
   {
      _imports = imports;
      Assembly[] runtimeAndPackageAssemblies = [typeof(object).Assembly, Assembly.Load("System.Runtime"), ..assemblies];
      _references = [..runtimeAndPackageAssemblies.Select(it => MetadataReference.CreateFromFile(it.Location))];
      AnalyzerAssembly[] analyzerAssemblySnapshot = [..analyzerAssemblies];
      _packageAnalyzers = new(() => [..analyzerAssemblySnapshot.SelectMany(LoadAnalyzers)]);
      _options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable)
        .WithSpecificDiagnosticOptions([..RelevantSdkWarningIds.Select(it => new KeyValuePair<string, ReportDiagnostic>(it, ReportDiagnostic.Warn)),
                                        ..disabledWarningIds.Select(it => new KeyValuePair<string, ReportDiagnostic>(it, ReportDiagnostic.Suppress))]);
   }

   public async Task<IReadOnlyList<string>> GetPackageWarningsAsync(string code, string? referencingAssemblyCode = null, bool referenceBuiltAssembly = false)
   {
      var (source, compilation) = referencingAssemblyCode is null
                                     ? Compile("Consumer", code)
                                     : Compile("ConsumersOtherAssembly", referencingAssemblyCode, CreateReference(Compile("Consumer", code).Compilation, referenceBuiltAssembly));
      return [..(await GetPackageWarningsAsync(compilation)).Select(it => $"{it.Id} at {GetFlaggedCode(it, source)}")];
   }

   public async Task<IReadOnlyList<string>> GetPackageWarningMessagesAsync(string code) =>
      [..(await GetPackageWarningsAsync(Compile("Consumer", code).Compilation)).Select(it => it.GetMessage(CultureInfo.InvariantCulture))];

   public async Task<IReadOnlyList<string>> GetSdkWarningsAsync(string code)
   {
      var (source, compilation) = Compile("Consumer", code);
      return [..(await GetAnalyzerWarningsAsync(compilation, reportSuppressed: true))
               .Where(it => RelevantSdkWarningIds.Contains(it.Id))
               .Select(it => $"{it.Id} at {GetFlaggedCode(it, source)} {(it.IsSuppressed ? "is suppressed" : "warns")}")];
   }

   async Task<IEnumerable<Diagnostic>> GetPackageWarningsAsync(CSharpCompilation compilation)
   {
      var packageWarningIds = _packageAnalyzers.Value.SelectMany(it => it.SupportedDiagnostics).Select(it => it.Id).ToHashSet(StringComparer.Ordinal);
      return (await GetAnalyzerWarningsAsync(compilation, reportSuppressed: false)).Where(it => packageWarningIds.Contains(it.Id));
   }

   (string Source, CSharpCompilation Compilation) Compile(string assemblyName, string code, params MetadataReference[] otherAssemblies)
   {
      var source = _imports + code;
      var cancellation = TestContext.Current.CancellationToken;
      var compilation = CSharpCompilation.Create(assemblyName,
                                                 [CSharpSyntaxTree.ParseText(source, cancellationToken: cancellation)],
                                                 [.._references, ..otherAssemblies],
                                                 _options);
      compilation.GetDiagnostics(cancellation).GetFormattedErrors().Must().BeEmpty();
      return (source, compilation);
   }

   async Task<IEnumerable<Diagnostic>> GetAnalyzerWarningsAsync(CSharpCompilation compilation, bool reportSuppressed)
   {
      var analyzedCompilation = compilation.WithAnalyzers([..SdkAnalyzers.Value, .._packageAnalyzers.Value],
                                                          new CompilationWithAnalyzersOptions(new AnalyzerOptions([]),
                                                                                              onAnalyzerException: null,
                                                                                              concurrentAnalysis: false,
                                                                                              logAnalyzerExecutionTime: false,
                                                                                              reportSuppressedDiagnostics: reportSuppressed));
      var warnings = await analyzedCompilation.GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
      warnings.Where(it => it.Id == AnalyzerExceptionDiagnosticId).Select(it => it.ToString()).Must().BeEmpty();
      return warnings.Where(it => it.Location.IsInSource).OrderBy(it => it.Location.SourceSpan.Start).ThenBy(it => it.Id, StringComparer.Ordinal);
   }

   static MetadataReference CreateReference(CSharpCompilation compilation, bool builtAssembly)
   {
      if(!builtAssembly) return compilation.ToMetadataReference();
      using var image = new MemoryStream();
      compilation.Emit(image, cancellationToken: TestContext.Current.CancellationToken).Success.Must().BeTrue();
      image.Position = 0;
      return MetadataReference.CreateFromStream(image);
   }

   static string GetFlaggedCode(Diagnostic warning, string source) => source.Substring(warning.Location.SourceSpan.Start, warning.Location.SourceSpan.Length);

   static IReadOnlyList<DiagnosticAnalyzer> LoadAnalyzers(AnalyzerAssembly assembly)
   {
      var analyzers = assembly.LoadAnalyzers();
      analyzers.Must().NotBeEmpty();
      return analyzers;
   }

   static ImmutableArray<DiagnosticAnalyzer> LoadSdkAnalyzers()
   {
      IReadOnlyList<DiagnosticAnalyzer> analyzers =
         [..Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "SdkCodeQualityAnalyzers"), "*.dll")
                     .SelectMany(it => new AnalyzerAssembly(it).LoadAnalyzers())
                     .Where(it => it.SupportedDiagnostics.Any(diagnostic => RelevantSdkWarningIds.Contains(diagnostic.Id)))];
      analyzers.Must().NotBeEmpty();
      return [..analyzers];
   }
}
