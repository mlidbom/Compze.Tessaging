using Compze.Internals.Logging;
using Compze.Tessaging.Peers;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging.TessageBus._private.Outbox;

// ReSharper disable once ClassCannotBeInstantiated False positive: Outbox..cs creates the instance.
partial class Outbox
{
   sealed class HeldTeventResolution
   {
      internal enum Outcome
      {
         Bound,

         Stranded,

         Deleted
      }

      internal static Outcome Decide(KnownPeer peer, Type publishedWrapperType, TeventTypeClosure typeClosureAtPublication, ITypeMap typeMap) =>
         peer.IsSubscribedToWrapperType(publishedWrapperType)
            ? Outcome.Bound
            : typeClosureAtPublication.CanBeMatchedByAny(peer.HandledTessageTypes, typeMap)
               ? Outcome.Stranded
               : Outcome.Deleted;

      readonly KnownPeer _peer;
      readonly List<(ITessagingSqlLayer.HeldTevent Tevent, Outcome Outcome)> _tevents = [];

      internal HeldTeventResolution(KnownPeer peer) => _peer = peer;

      internal int Count => _tevents.Count;

      internal void Add(ITessagingSqlLayer.HeldTevent tevent, Outcome outcome) => _tevents.Add((tevent, outcome));

      internal IReadOnlyList<TessageId> GetTessageIds() => [.._tevents.Select(it => it.Tevent.TessageId)];

      internal IReadOnlyList<TessageId> GetTessageIds(Outcome outcome) => [.._tevents.Where(it => it.Outcome == outcome).Select(it => it.Tevent.TessageId)];

      internal IReadOnlyList<ITessagingSqlLayer.UnnumberedTessage> GetRowsToDeliver(IReadOnlyList<ITessagingSqlLayer.UnnumberedTessage> rows)
      {
         var removed = _tevents.Where(it => it.Outcome != Outcome.Bound).Select(it => it.Tevent.TessageId).ToHashSet();
         return [..rows.Where(it => !removed.Contains(it.TessageId))];
      }

      internal static void Log(IReadOnlyCollection<HeldTeventResolution> resolutions)
      {
         foreach(var peerTevents in resolutions.GroupBy(it => it._peer.Id, it => it._tevents))
         {
            var tevents = peerTevents.SelectMany(it => it).ToList();
            if(tevents.Count == 0) continue;
            var stranded = tevents.Where(it => it.Outcome == Outcome.Stranded).ToList();
            typeof(HeldTeventResolution).Log().Info($"The required peer {peerTevents.Key} has advertised its subscriptions. Of the {tevents.Count} tevent(s) held for it, {GetCount(Outcome.Bound)} match the subscriptions and are delivered in order, and {GetCount(Outcome.Deleted)} do not match and are deleted.");
            if(stranded.Count > 0)
               typeof(HeldTeventResolution).Log().Warning($"{stranded.Count} tevent(s) held for the peer {peerTevents.Key} matched its subscriptions with the types that they had when they were published, but do not match with their types in this build. They are stranded: they remain stored in the outbox, but are not delivered until this is resolved manually. Types: {string.Join(", ", stranded.Select(it => it.Tevent.TypeId.Type.FullName).Distinct())}.");

            int GetCount(Outcome outcome) => tevents.Count(it => it.Outcome == outcome);
         }
      }
   }
}
