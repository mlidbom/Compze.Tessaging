using Microsoft.Diagnostics.NETCore.Client;
using Microsoft.Diagnostics.Runtime;

namespace Compze.Tests.Infrastructure.Diagnostics;

public static class TestProcessDump
{
   public const string DiagnosticsDirectoryVariable = "COMPZE_TEST_DIAGNOSTICS_DIRECTORY";

   public static FileInfo Write(string reason) => WriteProcessDump(Environment.ProcessId, reason);

   public static FileInfo WriteProcessDump(int processId, string reason)
   {
      var directory = Directory.CreateDirectory(Environment.GetEnvironmentVariable(DiagnosticsDirectoryVariable)
                                             ?? Path.Combine(Path.GetTempPath(), "Compze", "Tests", "Diagnostics"));
      var dumpFile = new FileInfo(Path.Combine(directory.FullName, $"{SanitizeFileName(reason)}.pid{processId}.{DateTime.UtcNow:yyyyMMddTHHmmssfff}.dmp"));
      new DiagnosticsClient(processId).WriteDump(DumpType.WithHeap, dumpFile.FullName);
      return dumpFile;
   }

   public static string GetManagedThreadStack(FileInfo dump, int managedThreadId)
   {
      using var dataTarget = DataTarget.LoadDump(dump.FullName);
      using var runtime = dataTarget.ClrVersions.Single().CreateRuntime();
      var thread = runtime.Threads.SingleOrDefault(it => it.ManagedThreadId == managedThreadId);
      if(thread is null) return $"The dump holds no thread {managedThreadId}: it had ended.";
      return string.Join(Environment.NewLine, thread.EnumerateStackTrace().Select(frame => frame.Method?.Signature).OfType<string>());
   }

   static string SanitizeFileName(string text) => new([..text.Take(40).Select(character => char.IsLetterOrDigit(character) ? character : '_')]);
}
