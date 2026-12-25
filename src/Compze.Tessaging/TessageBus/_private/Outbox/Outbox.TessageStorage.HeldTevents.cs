using System.Collections.Concurrent;
using Compze.Internals.Contracts;
using Compze.Internals.TransactionsBX;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Peers;
using Compze.Tessaging.Peers._private;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;
using Compze.Threading.ResourceAccess;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.TessageBus._private.Outbox;

// ReSharper disable once ClassCannotBeInstantiated rider is plain confused
partial class Outbox
{
   partial class TessageStorage
   {
      const int MaxHeldTeventsPerBatch = 500;

      readonly KnownPeerMap _knownPeers;
      readonly IThreadShared<HashSet<Guid>> _storedTypeClosureIds = IThreadShared.New(new HashSet<Guid>());
      readonly ConcurrentDictionary<Guid, TeventTypeClosure> _typeClosures = new();

      volatile bool _canHaveHeldTevents;

      void PrepareToHold(ITessagingSqlLayer.HeldDeliveries heldFor)
      {
         _canHaveHeldTevents = true;
         _storedTypeClosureIds.Locked(stored =>
         {
            if(stored.Contains(heldFor.TypeClosure.Id)) return;
            TransactionScopeBX.SuppressAmbient(() => _sqlLayer.StoreTypeClosure(heldFor.TypeClosure));
            stored.Add(heldFor.TypeClosure.Id);
         });
      }

      public async Task ResolveHeldTeventsAsync(KnownPeer peer, CancellationToken cancellationToken)
      {
         //No lock for this read: a mark commits with its row, so the mark of every row that a round has numbered is there to be read.
         if(!_canHaveHeldTevents || (await _sqlLayer.GetHeldTeventsAsync(peer.Id, maxCount: 1, cancellationToken).caf()).Count == 0) return;

         var resolutions = new List<HeldTeventResolution>();
         do
         {
            cancellationToken.ThrowIfCancellationRequested();
            resolutions.Add(await RetryDeadlockVictimAsync("resolving the tevents held for a required peer", ResolveBatchAsync, cancellationToken).caf());
         } while(resolutions[^1].Count == MaxHeldTeventsPerBatch);
         HeldTeventResolution.Log(resolutions);

         Task<HeldTeventResolution> ResolveBatchAsync() =>
            TransactionScopeBX.ExecuteAsync(async () =>
            {
               await _sqlLayer.LockDeliveryStreamCounterAsync(NumberingLockId, cancellationToken).caf();
               return await ResolveAsync(peer, await _sqlLayer.GetHeldTeventsAsync(peer.Id, MaxHeldTeventsPerBatch, cancellationToken).caf(), cancellationToken).caf();
            });
      }

      async Task<HeldTeventResolution> ResolveAsync(KnownPeer peer, IReadOnlyList<ITessagingSqlLayer.HeldTevent> heldTevents, CancellationToken cancellationToken)
      {
         var resolution = new HeldTeventResolution(peer);
         foreach(var ofType in heldTevents.GroupBy(it => (it.TypeId, it.TypeClosureId)))
         {
            var typeClosure = await GetTypeClosureAsync(ofType.Key.TypeClosureId, cancellationToken).caf();
            var outcome = HeldTeventResolution.Decide(peer, ofType.Key.TypeId.Type, typeClosure, _typeMap);
            foreach(var tevent in ofType) resolution.Add(tevent, outcome);
         }

         await _sqlLayer.DeleteUndeliveredTessagesAsync(peer.Id, resolution.GetTessageIds(HeldTeventResolution.Outcome.Deleted), cancellationToken).caf();
         await _sqlLayer.StrandUndeliveredTessagesAsync(peer.Id, resolution.GetTessageIds(HeldTeventResolution.Outcome.Stranded), cancellationToken).caf();
         await _sqlLayer.DeleteHeldTeventMarksAsync(peer.Id, resolution.GetTessageIds(), cancellationToken).caf();
         return resolution;
      }

      async Task<TeventTypeClosure> GetTypeClosureAsync(Guid typeClosureId, CancellationToken cancellationToken)
      {
         if(_typeClosures.TryGetValue(typeClosureId, out var known)) return known;

         var stored = new TeventTypeClosure(await _sqlLayer.GetTypeClosureTypeIdsAsync(typeClosureId, cancellationToken).caf());
         State.Assert(stored.Id == typeClosureId, $"The outbox holds tevents published with the type closure {typeClosureId}, which is not stored as it was. Without it, nothing can tell whether the peer they are held for subscribes to them.");
         return _typeClosures.GetOrAdd(typeClosureId, stored);
      }

      async Task<IReadOnlyList<ITessagingSqlLayer.HeldTevent>> GetHeldAmongAsync(EndpointId receiverId, IReadOnlyList<ITessagingSqlLayer.UnnumberedTessage> rows, CancellationToken cancellationToken) =>
         _canHaveHeldTevents ? await _sqlLayer.GetHeldTeventsAmongAsync(receiverId, [..rows.Select(it => it.TessageId)], cancellationToken).caf() : [];
   }
}
