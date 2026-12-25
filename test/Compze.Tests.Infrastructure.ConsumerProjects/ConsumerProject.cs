using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using Compze.Must;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Compze.Tests.Infrastructure.ConsumerProjects;

public sealed class ConsumerProject
{
   const string ProjectName = "Consumer";
   const string ReferencedAssemblyName = "ConsumersOtherAssembly";

   static readonly CSharpCompilationOptions NullableLibraryOptions =
      new(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable);

   static readonly AdhocWorkspace Workspace = new();

   readonly ReferencedPackages _packages;
   readonly Project _project;

   public ConsumerProject(ReferencedPackages packages, IEnumerable<ConsumerFile> files, string? referencedAssemblyCode = null)
   {
      var referencedAssembly = referencedAssemblyCode is null ? [] : new[] { CompileReference(referencedAssemblyCode, packages) };
      _packages = packages;
      _project = files.Aggregate(CreateEmptyProject([..packages.MetadataReferences, ..referencedAssembly]),
                                 (accumulatedProject, file) => file.AddTo(accumulatedProject));
   }

   ConsumerProject(ReferencedPackages packages, Project project)
   {
      _packages = packages;
      _project = project;
   }

   public async Task<string> GetFileTextAsync(string name) =>
      (await _project.Documents.Single(it => it.Name == name).GetTextAsync(TestContext.Current.CancellationToken)).ToString();

   public async Task<IReadOnlyList<string>> GetErrorsAsync() =>
      (await GetCompilationAsync()).GetDiagnostics(TestContext.Current.CancellationToken).GetFormattedErrors();

   public async Task<IReadOnlyList<string>> GetWarningsAsync() =>
      [..(await GetAnalyzerDiagnosticsAsync()).Select(it => $"{it.Id} at {GetFlaggedCode(it)}")];

   public async Task<IReadOnlyList<string>> GetWarningMessagesAsync() =>
      [..(await GetAnalyzerDiagnosticsAsync()).Select(it => it.GetMessage(CultureInfo.InvariantCulture))];

   public async Task<IReadOnlyList<string>> GetCodeFixTitlesAsync(string flaggedCode) =>
      [..(await GetCodeFixesAsync(flaggedCode)).Select(it => it.Title)];

   public async Task<ConsumerProject> ApplyCodeFixAsync(string flaggedCode) =>
      await ApplyCodeActionAsync((await GetCodeFixesAsync(flaggedCode)).Single());

   public async Task<ConsumerProject> ApplyFixAllAsync(string? diagnosticId = null) => await ApplyCodeActionAsync(await _packages.GetFixAllActionAsync(_project, diagnosticId));

   public async Task<Assembly> CompileAndLoadAsync()
   {
      using var image = new MemoryStream();
      var emitted = (await GetCompilationAsync()).Emit(image, cancellationToken: TestContext.Current.CancellationToken);
      emitted.Diagnostics.GetFormattedErrors().Must().BeEmpty();
      image.Position = 0;
      return new AssemblyLoadContext(ProjectName, isCollectible: true).LoadFromStream(image);
   }

   async Task<ConsumerProject> ApplyCodeActionAsync(CodeAction fix)
   {
      var changes = (await fix.GetOperationsAsync(TestContext.Current.CancellationToken)).OfType<ApplyChangesOperation>().Single();
      return new ConsumerProject(_packages, changes.ChangedSolution.GetProject(_project.Id)!);
   }

   async Task<IReadOnlyList<CodeAction>> GetCodeFixesAsync(string flaggedCode) =>
      await _packages.GetCodeFixesAsync(await GetWarningAsync(flaggedCode), _project);

   async Task<Diagnostic> GetWarningAsync(string flaggedCode) => (await GetAnalyzerDiagnosticsAsync()).Single(it => GetFlaggedCode(it) == flaggedCode);

   async Task<Compilation> GetCompilationAsync() => (await _project.GetCompilationAsync(TestContext.Current.CancellationToken))!;

   Task<IReadOnlyList<Diagnostic>> GetAnalyzerDiagnosticsAsync() => _packages.GetWarningsAsync(_project);

   static string GetFlaggedCode(Diagnostic warning) => warning.Location.SourceTree!.GetText().ToString(warning.Location.SourceSpan);

   static Project CreateEmptyProject(IEnumerable<MetadataReference> assemblies) =>
      Workspace.CurrentSolution.AddProject(ProjectName, ProjectName, LanguageNames.CSharp)
           .WithCompilationOptions(NullableLibraryOptions)
           .WithParseOptions(new CSharpParseOptions(LanguageVersion.Latest))
           .WithMetadataReferences(assemblies);

   static MetadataReference CompileReference(string code, ReferencedPackages packages)
   {
      var compilation = CSharpCompilation.Create(ReferencedAssemblyName,
                                                 [CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken)],
                                                 packages.MetadataReferences,
                                                 NullableLibraryOptions);
      compilation.GetDiagnostics(TestContext.Current.CancellationToken).GetFormattedErrors().Must().BeEmpty();
      return compilation.ToMetadataReference();
   }
}
