using Compze.Internals.Logging;
using Compze.Tessaging.Endpoints;
using Compze.Threading.ResourceAccess;

namespace Compze.Tessaging.TessageBus._private.Outbox;

// ReSharper disable once ClassCannotBeInstantiated False positive: Outbox..cs creates the instance.
partial class Outbox
{
   internal sealed class HeldTeventLog
   {
      const long FirstWarningCount = 1_000;

      readonly IThreadShared<Dictionary<EndpointId, long>> _countsByPeer = IThreadShared.New(new Dictionary<EndpointId, long>());

      internal void ReportStart(IReadOnlySet<EndpointId> requiredPeerIds, IReadOnlyList<(EndpointId PeerId, long Count)> heldCounts)
      {
         _countsByPeer.Locked(counts =>
         {
            foreach(var (peerId, count) in heldCounts) counts[peerId] = count;
         });
         var countsByPeer = heldCounts.ToDictionary(it => it.PeerId, it => it.Count);
         foreach(var peerId in requiredPeerIds)
            this.Log().Info($"Exactly-once tevents are held for the required peer {peerId} until it is discovered. Tevents already held from before this start: {countsByPeer.GetValueOrDefault(peerId)}.");
         foreach(var (peerId, count) in heldCounts.Where(it => !requiredPeerIds.Contains(it.PeerId)))
            this.Log().Info($"{count} exactly-once tevent(s) are held from before this start for the peer {peerId}, which this endpoint no longer requires. Once it is discovered, those it subscribes to are delivered, and the rest are deleted.");
      }

      internal void ReportHeldTevents(EndpointId peerId, int count)
      {
         var (before, after) = _countsByPeer.Locked(counts =>
         {
            var previous = counts.GetValueOrDefault(peerId);
            return (previous, counts[peerId] = previous + count);
         });
         if(GetWarningLevel(after) > GetWarningLevel(before))
            this.Log().Warning($"{after} exactly-once tevents are held for the required peer {peerId}, which has not been discovered since this endpoint started. They are stored, without a limit, until the peer is discovered. If the peer will never be started, stop requiring it.");
      }

      internal void ReportResolved(EndpointId peerId) => _countsByPeer.Locked(it => it.Remove(peerId));

      static int GetWarningLevel(long count)
      {
         var level = 0;
         for(var warningCount = FirstWarningCount; count >= warningCount; warningCount *= 10) level++;
         return level;
      }
   }
}
