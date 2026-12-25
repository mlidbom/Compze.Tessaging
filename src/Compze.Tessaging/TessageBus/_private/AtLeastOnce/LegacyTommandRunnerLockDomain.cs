using Compze.Threading;
using Compze.Threading.Interprocess;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.TessageBus._private.AtLeastOnce;

sealed class LegacyTommandRunnerLockDomain
{
   //todo: Temporary, a migration from Tessaging 0.39 and earlier (Magnus, 2026-12-09, on topic 0bc908de8f97441fb8dc6e5dcde48732).
   //   Delete this class and its use in TommandRunnerOwnership in a later release, once no deployment runs an earlier version, and say
   //   in that release's changelog to upgrade through the release that has it.

   const string IdFileName = "lock-domain.id";
   const string DomainLockFileName = "lock-domain.lock";
   const string RunnerLockExtension = ".lock";

   readonly DirectoryInfo _directory;

   internal LegacyTommandRunnerLockDomain(DirectoryInfo directory) => _directory = directory;

   internal async Task<Guid?> FindIdAsync(CancellationToken cancellationToken)
   {
      var file = Path.Combine(_directory.FullName, IdFileName);
      return File.Exists(file) ? Guid.Parse(await File.ReadAllTextAsync(file, cancellationToken).caf()) : null;
   }

   internal async Task<IProcessLockHold?> TryTakeRunnerLockAsync(string name, string purpose, CancellationToken cancellationToken)
   {
      using var domainLock = await IProcessLock.New(new FileInfo(Path.Combine(_directory.FullName, DomainLockFileName)))
                                               .TakeAsync($"taking the tommand runner lock {name} of an earlier version of Tessaging", WaitTimeout.Infinite, cancellationToken).caf();
      return await IProcessLock.New(new FileInfo(Path.Combine(_directory.FullName, name + RunnerLockExtension))).TryTakeAsync(purpose, WaitTimeout.Zero, cancellationToken).caf();
   }
}
