using System.Diagnostics;

namespace Compze.Tests.Infrastructure.FileSystem;

public sealed class TemporaryDirectory : IDisposable
{
   static readonly TimeSpan FileReleaseTimeout = TimeSpan.FromSeconds(10);

   public TemporaryDirectory() => Directory = TestProcessDirectory.GetOrCreateSubdirectory("TemporaryDirectories").CreateSubdirectory(Guid.NewGuid().ToString("N"));

   public DirectoryInfo Directory { get; }

   public FileInfo File(string name) => new(Path.Combine(Directory.FullName, name));

   public void Dispose()
   {
      var stopwatch = Stopwatch.StartNew();
      while(true)
      {
         try
         {
            Directory.Delete(recursive: true);
            return;
         }
         catch(Exception exception) when(IsFileInUse(exception))
         {
            if(stopwatch.Elapsed > FileReleaseTimeout)
#pragma warning disable CA1065 // rationale:violation-approved:Magnus-2026-12-05: a directory a test leaves behind is a failure the run must report, and only this exception names who holds the file. CA1065 objects that it can hide an exception thrown in a using's body: specifications that dispose it with the specification class, as most do, have xUnit report both.
               throw new IOException($"""
                                      Couldn't delete the temporary directory {Directory.FullName} in {FileReleaseTimeout}: a process still holds one of its files.
                                      {FileHolderDiagnostics.DescribeDirectoryFileHolders(Directory)}
                                      """, exception);
#pragma warning restore CA1065
            Thread.Sleep(50);
         }
      }

      static bool IsFileInUse(Exception exception) => exception is UnauthorizedAccessException or IOException { HResult: SharingViolation or LockViolation };
   }

   const int SharingViolation = unchecked((int)0x80070020);
   const int LockViolation = unchecked((int)0x80070021);
}
