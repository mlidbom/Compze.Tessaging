using Compze.Hosting.SameMachine;
using Compze.Tests.Infrastructure.FileSystem;
using Compze.Threading.Interprocess;

namespace Compze.Tessaging.Tests.Infrastructure.Hosting;

public sealed class TemporaryEndpointRegistry : IDisposable
{
   readonly TemporaryDirectory _temporaryDirectory = new();

   readonly TimeProvider _clock;

   public TemporaryEndpointRegistry() : this(TimeProvider.System) {}

   public TemporaryEndpointRegistry(TimeProvider clock)
   {
      _clock = clock;
      Registry = OpenAnotherInstance();
   }

   public DirectoryInfo Directory => _temporaryDirectory.Directory;

   public InterprocessEndpointRegistry Registry { get; }

   public FileInfo BackingFile => GetBackingFile(Directory);

   public InterprocessEndpointRegistry OpenAnotherInstance() => InterprocessEndpointRegistry.OpenOrCreate(Directory.Name, Directory, _clock);

   static FileInfo GetBackingFile(DirectoryInfo directory) => directory.EnumerateFiles("*.mmf", SearchOption.AllDirectories).Single();

   public static IAwaitableMutex OpenRegistryMutex(DirectoryInfo directory) => IAwaitableMutex.NewGlobal(new FileInfo($"{GetBackingFile(directory).FullName}.signal"));

   public byte[] CorruptBackingFile()
   {
      using var mutex = OpenRegistryMutex(Directory);
      return mutex.Update(() =>
      {
         OverwriteStartOfBackingFile([1, 0, 0, 0, 0xff]);
         return ReadBackingFile();
      });
   }

   public void RestoreBackingFile(byte[] bytes)
   {
      using var mutex = OpenRegistryMutex(Directory);
      mutex.Update(() => OverwriteStartOfBackingFile(bytes));
   }

   void OverwriteStartOfBackingFile(byte[] bytes)
   {
      using var stream = BackingFile.Open(FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
      stream.Write(bytes);
   }

   public byte[] ReadBackingFile()
   {
      using var stream = BackingFile.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
      var bytes = new byte[stream.Length];
      stream.ReadExactly(bytes);
      return bytes;
   }

   public void Dispose()
   {
      Registry.Dispose();
      _temporaryDirectory.Dispose();
   }
}
