using Compze.Hosting.SameMachine;
using Compze.Tests.Infrastructure.FileSystem;
using Compze.Threading.Interprocess;

namespace Compze.Tessaging.Tests.Infrastructure.Hosting;

///<summary>A real <see cref="InterprocessEndpointRegistry"/> isolated from every other test, in a <see cref="TemporaryDirectory"/> of its own.<br/>
/// Disposing it disposes the registry and deletes the directory, with the registry's files. Specifications can hold its mutex or damage its file<br/>
/// to simulate an external failure.</summary>
public sealed class TemporaryEndpointRegistry : IDisposable
{
   readonly TemporaryDirectory _temporaryDirectory = new();

   readonly TimeProvider _clock;

   public TemporaryEndpointRegistry() : this(TimeProvider.System) {}

   ///<summary>All instances of this registry share <paramref name="clock"/> for their waits and handovers.</summary>
   public TemporaryEndpointRegistry(TimeProvider clock)
   {
      _clock = clock;
      Registry = OpenAnotherInstance();
   }

   public DirectoryInfo Directory => _temporaryDirectory.Directory;

   public InterprocessEndpointRegistry Registry { get; }

   public FileInfo BackingFile => GetBackingFile(Directory);

   ///<summary>Another instance of <see cref="Registry"/>, opened on its name and directory as another process would open it.<br/>
   /// The caller disposes it, before this is disposed.</summary>
   public InterprocessEndpointRegistry OpenAnotherInstance() => InterprocessEndpointRegistry.OpenOrCreate(Directory.Name, Directory, _clock);

   static FileInfo GetBackingFile(DirectoryInfo directory) => directory.EnumerateFiles("*.mmf", SearchOption.AllDirectories).Single();

   ///<summary>The mutex of the registry in <paramref name="directory"/>: the <see cref="IAwaitableMutex"/> over its file's signal, <c>{file}.signal</c>.</summary>
   public static IAwaitableMutex OpenMutexIn(DirectoryInfo directory) => IAwaitableMutex.NewGlobal(new FileInfo($"{GetBackingFile(directory).FullName}.signal"));

   ///<summary>Overwrites the start of the registry's file, under its mutex, so that no process can read the registry any more:<br/>
   /// the external failure of a file damaged by something else. Returns the file's bytes as damaged.</summary>
   public byte[] CorruptBackingFile()
   {
      using var mutex = OpenMutexIn(Directory);
      return mutex.Update(() =>
      {
         OverwriteStartOfBackingFile([1, 0, 0, 0, 0xff]);
         return ReadBackingFile();
      });
   }

   ///<summary>Overwrites the registry's file with <paramref name="bytes"/>, as <see cref="ReadBackingFile"/> returned them before <see cref="CorruptBackingFile"/>,<br/>
   /// under its mutex, so that the registry can be read again.</summary>
   public void RestoreBackingFile(byte[] bytes)
   {
      using var mutex = OpenMutexIn(Directory);
      mutex.Update(() => OverwriteStartOfBackingFile(bytes));
   }

   void OverwriteStartOfBackingFile(byte[] bytes)
   {
      using var stream = BackingFile.Open(FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
      stream.Write(bytes);
   }

   ///<summary>The bytes of the registry's file, read while the registry holds the file open, shared for reading and writing.</summary>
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
