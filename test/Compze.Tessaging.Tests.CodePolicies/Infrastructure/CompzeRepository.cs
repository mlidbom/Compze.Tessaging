using System.Xml.Linq;
using Compze.Internals.Contracts;
using Compze.SystemBX;
using static Compze.Internals.Contracts.Contract;

namespace Compze.Tessaging.Tests.CodePolicies.Infrastructure;

static class CompzeRepository
{
   const string SolutionFileName = "Compze.Tessaging.slnx";

   static string Root { get; } = FindRoot();

   static readonly IReadOnlySet<string> ProjectPaths = ReadProjectPathsFromSolution();

   static bool HasSourceTree { get; } = Directory.Exists(Path.Combine(Root, "src")) && Directory.Exists(Path.Combine(Root, "test"));

   public static string SourceFolder(params string[] relativePath)
   {
      State.Assert(HasSourceTree,
                   () => $"{Root} holds {SolutionFileName} but no src and test directories, so the tests are running from a copy of the repository rather than from the repository itself, and no source file is reachable.");
      return Path.Combine([Root, .. relativePath]);
   }

   public static IEnumerable<string> LibraryProjectNames => GetProjectNamesInFolder("src");

   public static IEnumerable<string> TestProjectNames => GetProjectNamesInFolder("test");

   public static IEnumerable<string> WebsiteProjectNames => GetProjectNamesInFolder("website");

   public static IEnumerable<string> ProjectNames => [.. LibraryProjectNames, .. TestProjectNames, .. WebsiteProjectNames];

   public static bool IsLibraryProject(string projectName) => ProjectPaths.Contains($"src/{projectName}/{projectName}.csproj");

   public static bool IsTestProject(string projectName) => ProjectPaths.Contains($"test/{projectName}/{projectName}.csproj");

   public static bool IsRepoProject(string projectName) => IsLibraryProject(projectName) || IsTestProject(projectName) || ProjectPaths.Contains($"website/{projectName}/{projectName}.csproj");

   public static bool IsWhiteBoxTestProject(string projectName) =>
      IsTestProject(projectName) && (projectName.EndsWithOrdinal("InternalSpecifications") || projectName.EndsWithOrdinal(".Internals"));

   static IEnumerable<string> GetProjectNamesInFolder(string folder) =>
      ProjectPaths.Select(path => path.Split('/'))
                  .Where(segments => segments.Length == 3
                                  && string.Equals(segments[0], folder, StringComparison.OrdinalIgnoreCase)
                                  && string.Equals(segments[1], Path.GetFileNameWithoutExtension(segments[2]), StringComparison.OrdinalIgnoreCase))
                  .Select(segments => segments[1]);

   static IReadOnlySet<string> ReadProjectPathsFromSolution()
   {
      var projectPaths = XDocument.Load(Path.Combine(Root, SolutionFileName))
                                  .Descendants("Project")
                                  .Select(project => project.Attribute("Path")!.Value.Replace('\\', '/'))
                                  .ToHashSet(StringComparer.OrdinalIgnoreCase);

      State.Assert(projectPaths.Count > 0, () => $"{Path.Combine(Root, SolutionFileName)} contains no csproj paths. The code policies would pass without checking any assemblies.");
      return projectPaths;
   }

   static string FindRoot()
   {
      var directory = new DirectoryInfo(AppContext.BaseDirectory);
      while(directory is not null && !File.Exists(Path.Combine(directory.FullName, SolutionFileName)))
         directory = directory.Parent;

      State.Assert(directory is not null, () => $"Found no {SolutionFileName} above {AppContext.BaseDirectory}. A test runner that copies the assembly out of the repository must copy the solution file with it - see this project's .ncrunchproject.");
      return directory.FullName;
   }
}
