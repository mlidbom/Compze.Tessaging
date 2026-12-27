using System.Globalization;

namespace Compze.Tessaging.Hosting.Testing._private;

static class TestProcessDirectory
{
   const string Variable = "COMPZE_TEST_PROCESS_DIRECTORY";
   const string CleanupFlagKey = "Compze.TestProcessDirectory.DeletedAsTheProcessExited";

   static readonly Lazy<DirectoryInfo> ProcessDirectory = new(GetProcessDirectory);

   internal static DirectoryInfo GetOrCreateSubdirectory(string name) => Directory.CreateDirectory(Path.Combine(ProcessDirectory.Value.FullName, name));

   static DirectoryInfo GetProcessDirectory()
   {
      var processDirectoryPath = Path.Combine(Path.GetTempPath(), "Compze", "Tests", Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
      var inheritedDirectoryPath = Environment.GetEnvironmentVariable(Variable);
      if(inheritedDirectoryPath != null && inheritedDirectoryPath != processDirectoryPath) return new DirectoryInfo(inheritedDirectoryPath);

      Environment.SetEnvironmentVariable(Variable, processDirectoryPath);
      AppDomain.CurrentDomain.ProcessExit += (_, _) => DeleteOnProcessExit(new DirectoryInfo(processDirectoryPath));
      return new DirectoryInfo(processDirectoryPath);
   }

   static void DeleteOnProcessExit(DirectoryInfo directory)
   {
      //The handlers of ProcessExit run sequentially on one thread. The first one deletes the directory, and the others return
      //here.
      if(AppContext.GetData(CleanupFlagKey) is true) return;
      AppContext.SetData(CleanupFlagKey, true);

      if(!directory.Exists) return;
      try
      {
         directory.Delete(recursive: true);
      }
#pragma warning disable CA1031 // The process is exiting: standard error, where the test runner stores it, is the only place left to report the failure.
      catch(Exception exception)
#pragma warning restore CA1031
      {
         Console.Error.WriteLine($"""
                                  Compze couldn't delete all of the test process's directory {directory.FullName} as the process exited: {exception.Message}
                                  A file still open, such as one of a TestingEndpointHost that was never disposed, can't be deleted. Left behind:
                                  {string.Join(Environment.NewLine, directory.EnumerateFiles("*", SearchOption.AllDirectories).Select(it => it.FullName))}
                                  """);
      }
   }
}
