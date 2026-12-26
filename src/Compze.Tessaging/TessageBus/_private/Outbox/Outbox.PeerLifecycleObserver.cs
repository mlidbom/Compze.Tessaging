using Compze.Internals.Contracts;
using Compze.Internals.Logging;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Threading.Tasks;
using Compze.Tessaging.Peers;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;
using Compze.Tessaging.Peers._private;
using Compze.Tessaging._private.Routing;

namespace Compze.Tessaging.TessageBus._private.Outbox;

// ReSharper disable once ClassCannotBeInstantiated False positive: Outbox..cs creates the instance.
partial class Outbox
{
   internal class PeerLifecycleObserver : IPeerLifecycleObserver
   {
      readonly ITessageStorage _storage;
      readonly TeventTypeClosures _teventTypeClosures;
      readonly HeldTeventLog _heldTeventLog;

      internal PeerLifecycleObserver(ITessageStorage storage, TeventTypeClosures teventTypeClosures, HeldTeventLog heldTeventLog)
      {
         _heldTeventLog = heldTeventLog;
         _storage = storage;
         _teventTypeClosures = teventTypeClosures;
      }

      public async Task PeerDiscoveredAsync(KnownPeer peer, CancellationToken cancellationToken)
      {
         //The registry notifies its observers outside any transaction. This read omits stranded rows, but only a peer that is
         //already known can have any. So at first discovery it returns everything that is bound to the peer. Tevents held for a
         //required peer are not included. They are bound only once the peer's advertisement is stored, so that a crash can't
         //leave a tevent bound to a peer that this endpoint doesn't know.
         var existingDeliveries = await _storage.GetUndeliveredTessagesForEndpointAsync(peer.Id, cancellationToken).caf();
         State.Assert(existingDeliveries.Count == 0,
                      $"First contact with peer {peer.Id}, but {existingDeliveries.Count} tessage(s) are already bound to its identity (types: {FormatDistinctTypeNames(existingDeliveries.Select(it => it.TypeId))}). "
                          + $"These rows violate the binding invariant. A tessage can be bound to a peer only after its first advertisement is recorded. Before that, a tevent can only be held for it.");
      }

      public async Task AdvertisementAppliedAsync(KnownPeer peer, CancellationToken cancellationToken)
      {
         await _storage.ResolveHeldTeventsAsync(peer, cancellationToken).caf();
         _heldTeventLog.ReportResolved(peer.Id);
      }

      public async Task<bool> PeerAdvertisementReplacedAsync(KnownPeer previous, KnownPeer current, CancellationToken cancellationToken)
      {
         //The registry notifies its observers without an ambient transaction, so this read runs in no transaction. Only if the
         //peer no longer subscribes to or handles some of the undelivered tessages are they marked as stranded below, in a
         //separate transaction.
         var undelivered = await _storage.GetUndeliveredTessagesForEndpointAsync(current.Id, cancellationToken).caf();
         if(undelivered.Count == 0) return false;

         List<ITessagingSqlLayer.UndeliveredTessage> renouncedTevents = [], unsupportedTommands = [];
         foreach(var tessage in undelivered)
         {
            var tessageType = tessage.TypeId.Type;
            if(tessageType.Is<ITevent>())
            {
               //The peer's advertisement, as this endpoint reads it, omits subscriptions to types that this endpoint doesn't map.
               //An earlier run of this endpoint, which mapped more types, may have published this row. So the type closure is
               //asserted again. Otherwise a tevent could be stranded because the subscription that matches it was omitted.
               _teventTypeClosures.AssertTypeClosureMapped(tessageType);
               if(!current.IsSubscribedToWrapperType(tessageType)) renouncedTevents.Add(tessage);
            } else if(!current.CanHandle(tessageType))
            {
               unsupportedTommands.Add(tessage);
            }
         }

         if(renouncedTevents.Count == 0 && unsupportedTommands.Count == 0) return false;

         //Both kinds are marked in one transaction, so all of them are stranded or none is. A row that was received between the
         //read above, which is in no transaction, and this transaction is left as it is.
         await _storage.MarkUndeliveredTessagesAsStrandedAsync(current.Id, [..renouncedTevents.Concat(unsupportedTommands).Select(it => it.TessageId)], cancellationToken).caf();
         LogRenouncedTevents();
         LogUnsupportedTommands();
         return true;

         void LogRenouncedTevents()
         {
            if(renouncedTevents.Count == 0) return;
            this.Log().Warning($"Peer {current.Id}'s replaced advertisement no longer subscribes to the type(s) of {renouncedTevents.Count} undelivered tevent(s) bound to it. They lost their audience by that audience's own choice and are stranded: stored, visible, and not delivered, awaiting explicit resolution. Types: {FormatDistinctTypeNames(renouncedTevents.Select(it => it.TypeId))}.");
         }

         void LogUnsupportedTommands()
         {
            if(unsupportedTommands.Count == 0) return;
            this.Log().Warning($"Peer {current.Id}'s replaced advertisement no longer handles the type(s) of {unsupportedTommands.Count} undelivered tommand(s) bound to it - someone commanded an action that now has no handler there, almost certainly a deployment error. They are stranded: stored, visible, and not delivered, awaiting explicit resolution. Types: {FormatDistinctTypeNames(unsupportedTommands.Select(it => it.TypeId))}.");
         }
      }

      static string FormatDistinctTypeNames(IEnumerable<TypeId> typeIds) => string.Join(", ", typeIds.Select(it => it.Type.FullName).Distinct());
   }
}
