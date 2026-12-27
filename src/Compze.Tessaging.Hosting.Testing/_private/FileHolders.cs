using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Compze.Tessaging.Hosting.Testing._private;

static partial class FileHolders
{
   //refactor: A copy of FileSystem.FileHolderDiagnostics in Compze.Tests.Infrastructure, which FileSystem.TemporaryDirectory uses. Compze and
   //   Compze.Threading have copies in their test infrastructure too. A package of Compze's could offer it to all of them.
   internal static string Describe(DirectoryInfo directory) =>
      string.Join(Environment.NewLine, directory.EnumerateFiles("*", SearchOption.AllDirectories)
                                                .Select(file => $"{file.FullName} is held by: {DescribeFileHolders(file)}"));

   static string DescribeFileHolders(FileInfo file)
   {
      if(!OperatingSystem.IsWindows()) return "(available only on Windows)";
      try
      {
         var processIds = GetFileHolderProcessIds(file);
         return processIds.Count == 0 ? "no process" : string.Join(", ", processIds.Select(DescribeProcess));
      }
      catch(IOException exception) //The description is part of another failure's message. That failure must be reported even if the description can't be created.
      {
         return $"(couldn't identify file holders: {exception.Message})";
      }
   }

   static string DescribeProcess(int processId)
   {
      if(processId == Environment.ProcessId) return $"{processId} (this process)";
      try
      {
         using var process = Process.GetProcessById(processId);
         return $"{processId} ({process.ProcessName})";
      }
      //Process.GetProcessById throws an ArgumentException if no process with the id is running. Process.ProcessName throws an
      //InvalidOperationException if the process has exited since.
      catch(Exception exception) when(exception is ArgumentException or InvalidOperationException)
      {
         return $"{processId} (exited since)";
      }
   }

   static IReadOnlyList<int> GetFileHolderProcessIds(FileInfo file)
   {
      using var handle = CreateFile(file.FullName, FileReadAttributes, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, FileFlagBackupSemantics, IntPtr.Zero);
      if(handle.IsInvalid) throw new IOException($"Couldn't open {file.FullName} to identify its holders", Marshal.GetHRForLastWin32Error());

      var information = new byte[64 * 1024];
      var status = NtQueryInformationFile(handle, out _, information, information.Length, FileProcessIdsUsingFileInformation);
      if(status != 0) throw new IOException($"NtQueryInformationFile failed with NTSTATUS 0x{status:X8} identifying holders of {file.FullName}");

      var count = MemoryMarshal.Read<int>(information);
      var processIds = MemoryMarshal.Cast<byte, nuint>(information.AsSpan(IntPtr.Size))[..count];
      return [..processIds.ToArray().Select(it => (int)it)];
   }

   const uint FileReadAttributes = 0x80;
   const uint FileFlagBackupSemantics = 0x02000000;
   const int FileProcessIdsUsingFileInformation = 47;

   [StructLayout(LayoutKind.Sequential)]
   struct IoStatusBlock
   {
      public IntPtr Status;
      public UIntPtr Information;
   }

   [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial SafeFileHandle CreateFile(string fileName, uint desiredAccess, FileShare shareMode, IntPtr securityAttributes, FileMode creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

   [LibraryImport("ntdll.dll")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int NtQueryInformationFile(SafeFileHandle fileHandle, out IoStatusBlock ioStatusBlock, [Out] byte[] fileInformation, int length, int fileInformationClass);
}
