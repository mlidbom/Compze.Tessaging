using Compze.Threading.ResourceAccess;
using Compze.Internals.Contracts;
using Compze.Threading.Tasks;
using Compze.Threading.Interprocess;
using Compze.Internals.TransactionsBX;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging.TessageBus._internal.AtLeastOnce;

namespace Compze.Tessaging.TessageBus._private.AtLeastOnce;

sealed class TommandRunnerOwnership(ITessagingSqlLayer.IInboxSqlLayer storage, EndpointId endpointId, TommandRunnerLockDomain lockDomain)
{
   readonly ITessagingSqlLayer.IInboxSqlLayer _storage = storage;
   readonly TommandRunnerLockDomain _lockDomain = lockDomain;
   readonly EndpointId _endpointId = endpointId;
   readonly Guid _generation = Guid.NewGuid();
   IProcessLockHold? _runnerLock;
   //After a failed stop, a writer may still be running. These references prevent the operating system's locks from being released
   //before the writers have ended or the process ends.
   static readonly IThreadShared<HashSet<IProcessLockHold>> ProcessRunnerLocks = IThreadShared.New(new HashSet<IProcessLockHold>());

   internal Guid Generation => _generation;

   internal async Task OpenAsync(CancellationToken cancellationToken)
   {
      var initial = await TransactionScopeBX.ExecuteAsync(async () =>
      {
         if(await ReadLockedAsync(forUpdate: true, cancellationToken).caf() is {} existing) return existing;
         var created = TommandRunnerOwnershipState.Create();
         await WriteAsync(created, insert: true, cancellationToken).caf();
         return created;
      }).caf();

      var directory = _lockDomain.GetOrCreateDirectory();
      var domain = await _lockDomain.OpenAsync(cancellationToken).caf();
      var machine = await TommandRunnerLockDomain.FindMachineIdAsync(cancellationToken).caf();
      var runnerLockName = $"{_endpointId}-{initial.StoreId:N}";
      var purpose = $"running at-least-once tommands of endpoint {_endpointId}";
      var runnerLock = await _lockDomain.TakeRunnerLockAsync(runnerLockName, purpose, cancellationToken).caf();
      try
      {
         var legacyDomainId = await _lockDomain.GetLegacyDomain().FindIdAsync(cancellationToken).caf();
         using var legacyRunnerLock = initial.IsOpenIn(legacyDomainId, machine)
                                                  ? await _lockDomain.GetLegacyDomain().TryTakeRunnerLockAsync(runnerLockName, purpose, cancellationToken).caf()
                                                  : null;
         await TransactionScopeBX.ExecuteAsync(async () =>
         {
            var owner = (await ReadLockedAsync(forUpdate: true, cancellationToken).caf())._assert().NotNull();
            State.Assert(owner.StoreId == initial.StoreId);
            //A generation that an earlier version left open on this machine belongs to a process of that version. If this process
            //holds that version's runner lock, that process has ended.
            var isAbandonedLegacyGeneration = legacyRunnerLock != null && owner.IsOpenIn(legacyDomainId, machine);
            State.Assert(owner.Generation == null || owner.IsOwnedBy(domain, machine) || isAbandonedLegacyGeneration, () =>
               $"According to the database, the tommand runner of endpoint {_endpointId} is still open on {owner.Location} (generation {owner.Generation}). " +
               (owner.IsOpenIn(legacyDomainId, machine)
                   ? "A process with a version of Tessaging before 0.40.0-alpha is running it on this machine. Stop that process, and then start this one. "
                   : $"Its lock domain is {owner.LockDomainId}, but the lock domain of this process is {domain}, in {directory.FullName}. " +
                     "Start the endpoint again on the original machine, with the original account and directory, or restore the original persistent volume. " +
                     "Stop the endpoint normally there, and then move it. If the original machine has been lost, verify in another way that its work has ended before an administrator recovers the endpoint."));
            await WriteAsync(owner.WithOpenGeneration(domain, machine, _generation), false, cancellationToken).caf();
         }).caf();
         _runnerLock = runnerLock;
         ProcessRunnerLocks.Locked(it => it.Add(runnerLock));
      }
      catch
      {
         runnerLock.Dispose();
         throw;
      }
   }

   internal async Task AssertCurrentInTransactionAsync(CancellationToken cancellationToken)
   {
      var owner = await ReadLockedAsync(forUpdate: false, cancellationToken).caf();
      State.Assert(owner?.Generation == _generation, $"This process no longer owns endpoint {_endpointId}'s tommand runner generation {_generation}.");
   }

   internal async Task CloseAfterWorkEndedAsync()
   {
      if(_runnerLock is not {} runnerLock) return;
      await TransactionScopeBX.ExecuteAsync(async () =>
      {
         var owner = (await ReadLockedAsync(forUpdate: true, CancellationToken.None).caf())._assert().NotNull();
         State.Assert(owner.Generation == _generation);
         await WriteAsync(owner.WithClosedGeneration(), false, CancellationToken.None).caf();
      }).caf();
      runnerLock.Dispose();
      ProcessRunnerLocks.Locked(it => it.Remove(runnerLock));
      _runnerLock = null;
   }

   Task<TommandRunnerOwnershipState?> ReadLockedAsync(bool forUpdate, CancellationToken cancellationToken) =>
      _storage.LockAndReadRunnerOwnershipAsync(forUpdate, cancellationToken);

   Task WriteAsync(TommandRunnerOwnershipState owner, bool insert, CancellationToken cancellationToken) =>
      _storage.WriteRunnerOwnershipAsync(owner, insert, cancellationToken);
}
