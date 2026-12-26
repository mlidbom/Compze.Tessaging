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
         //The registry notifies its observers outside any transaction. This read returns everything that is bound to the peer,
         //except stranded rows, which only an already known peer can have. Tevents held for a required peer are not bound to it
         //yet. That happens only once its advertisement is stored, so that a crash can't leave a tevent bound to a peer that this
         //endpoint doesn't know.
         var existingDeliveries = await _storage.GetUndeliveredTessagesForEndpointAsync(peer.Id, cancellationToken).caf();
         State.Assert(existingDeliveries.Count == 0,
                      $"Peer {peer.Id} was discovered for the first time, but {existingDeliveries.Count} tessage(s) are already bound to it (types: {FormatDistinctTypeNames(existingDeliveries.Select(it => it.TypeId))}). "
                          + $"This should be impossible. A tessage can be bound to a peer only after the peer's first advertisement has been recorded. Before that, a tevent can only be held for the peer.");
      }

      public async Task AdvertisementAppliedAsync(KnownPeer peer, CancellationToken cancellationToken)
      {
         await _storage.ResolveHeldTeventsAsync(peer, cancellationToken).caf();
         _heldTeventLog.ReportResolved(peer.Id);
      }

      public async Task<bool> PeerAdvertisementReplacedAsync(KnownPeer previous, KnownPeer current, CancellationToken cancellationToken)
      {
         //The registry notifies its observers without an ambient transaction, so this read runs in no transaction. Tessages are
         //marked as stranded below, in a separate transaction, only if the peer has stopped subscribing to them or handling them.
         var undelivered = await _storage.GetUndeliveredTessagesForEndpointAsync(current.Id, cancellationToken).caf();
         if(undelivered.Count == 0) return false;

         List<ITessagingSqlLayer.UndeliveredTessage> renouncedTevents = [], unsupportedTommands = [];
         foreach(var tessage in undelivered)
         {
            var tessageType = tessage.TypeId.Type;
            if(tessageType.Is<ITevent>())
            {
               //This endpoint ignores the subscriptions in a peer's advertisement whose types it doesn't map. An earlier run of
               //this endpoint, which mapped more types, may have published this row. So the type closure is asserted again.
               //Otherwise a tevent could be stranded because the subscription that matches it was ignored.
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
            this.Log().Warning($"Peer {current.Id} no longer subscribes to the type(s) of {renouncedTevents.Count} undelivered tevent(s) that are bound to it, according to its new advertisement. They are stranded: they remain stored in the outbox, but are not delivered until this is resolved manually. Types: {FormatDistinctTypeNames(renouncedTevents.Select(it => it.TypeId))}.");
         }

         void LogUnsupportedTommands()
         {
            if(unsupportedTommands.Count == 0) return;
            this.Log().Warning($"Peer {current.Id} no longer handles the type(s) of {unsupportedTommands.Count} undelivered tommand(s) that are bound to it, according to its new advertisement. This is almost certainly a deployment error. They are stranded: they remain stored in the outbox, but are not delivered until this is resolved manually. Types: {FormatDistinctTypeNames(unsupportedTommands.Select(it => it.TypeId))}.");
         }
      }

      static string FormatDistinctTypeNames(IEnumerable<TypeId> typeIds) => string.Join(", ", typeIds.Select(it => it.Type.FullName).Distinct());
   }
}
