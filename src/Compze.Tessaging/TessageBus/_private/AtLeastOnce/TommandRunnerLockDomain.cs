using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Threading.Tasks;
using Compze.Threading;
using Compze.Threading.Interprocess;

namespace Compze.Tessaging.TessageBus._private.AtLeastOnce;

sealed class TommandRunnerLockDomain(DirectoryInfo? folder = null)
{
   const string IdFileName = "domain.id";
   const string LocksFolderName = "locks";
   const string DomainIdLockName = "lock domain id";

   readonly DirectoryInfo? _folder = folder;

   internal DirectoryInfo GetOrCreateDirectory()
   {
      if(_folder is {} folder)
      {
         folder.Create();
         return folder;
      }
      var accountDirectory = OperatingSystem.IsWindows() ? Environment.GetEnvironmentVariable("LOCALAPPDATA") : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
      State.Assert(accountDirectory != null && Path.IsPathFullyQualified(accountDirectory),
                   () => "The account running this endpoint needs a persistent local application data directory for its tommand runner.");
      return System.IO.Directory.CreateDirectory(Path.Combine(accountDirectory, "Compze", "TommandRunners"));
   }

   internal LegacyTommandRunnerLockDomain GetLegacyDomain() => new(GetOrCreateDirectory());

   internal static async Task<string?> FindMachineIdAsync(CancellationToken cancellationToken) =>
      OperatingSystem.IsWindows() ? Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null) as string
      : OperatingSystem.IsLinux() && File.Exists("/etc/machine-id") ? (await File.ReadAllTextAsync("/etc/machine-id", cancellationToken).caf()).Trim() : null;

   internal async Task<Guid> OpenAsync(CancellationToken cancellationToken)
   {
      var directory = GetOrCreateDirectory();
      using var domainIdLock = await CreateLockFamily(directory).CreateLock(DomainIdLockName).TakeAsync("reading or creating the tommand runner lock domain's id", WaitTimeout.Infinite, cancellationToken).caf();
      return await ReadOrCreateIdAsync(directory, cancellationToken).caf();
   }

   internal Task<IProcessLockHold> TakeRunnerLockAsync(string name, string purpose, CancellationToken cancellationToken) =>
      CreateLockFamily(GetOrCreateDirectory()).CreateLock(name).TakeAsync(purpose, WaitTimeout.Infinite, cancellationToken);

   static IProcessLockFamily CreateLockFamily(DirectoryInfo directory) => IProcessLockFamily.New(directory.CreateSubdirectory(LocksFolderName));

   static async Task<Guid> ReadOrCreateIdAsync(DirectoryInfo directory, CancellationToken cancellationToken)
   {
      var file = Path.Combine(directory.FullName, IdFileName);
      if(File.Exists(file)) return Guid.Parse(await File.ReadAllTextAsync(file, cancellationToken).caf());
      var id = Guid.NewGuid();
      var temporary = Path.Combine(directory.FullName, $"{id:N}.tmp");
      await File.WriteAllTextAsync(temporary, id.ToString("D"), cancellationToken).caf();
      File.Move(temporary, file);
      return id;
   }
}
