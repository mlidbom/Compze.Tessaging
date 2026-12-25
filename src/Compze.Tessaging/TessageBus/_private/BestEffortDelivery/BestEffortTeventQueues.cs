using Compze.Tessaging.Endpoints;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging.Peers;
using Compze.Threading;
using Compze.TypeIdentifiers;

using Compze.Tessaging._private.Transport.Advertisement;

namespace Compze.Tessaging.TessageBus._private.BestEffortDelivery;

partial class BestEffortTeventQueues : IDisposable
{
   internal const int MaximumQueuedTeventsPerPeer = 10_000;

   readonly ITypeMap _typeMap;
   readonly ITessagesInFlightTracker _tessagesInFlightTracker;
   readonly IMonitor _monitor = IMonitor.New();
   readonly Dictionary<EndpointId, PeerQueue> _queues = new();
   readonly HashSet<EndpointId> _unqueuedPeers;

   internal BestEffortTeventQueues(IReadOnlyList<EndpointId> requiredPeers, IReadOnlyList<EndpointId> unqueuedPeers, ITypeMap typeMap, ITessagesInFlightTracker tessagesInFlightTracker)
   {
      _typeMap = typeMap;
      _tessagesInFlightTracker = tessagesInFlightTracker;
      _unqueuedPeers = [..unqueuedPeers];
      foreach(var requiredPeer in requiredPeers.Distinct().Except(_unqueuedPeers))
         _queues.Add(requiredPeer, new PeerQueue(requiredPeer, isAwaitingDiscovery: true));
      foreach(var peerId in _unqueuedPeers)
         _queues.Add(peerId, new PeerQueue(peerId, isAwaitingDiscovery: false, disableOfflineQueueing: true));
   }

   internal PeerQueue GetOrCreateQueue(EndpointId peer) => _monitor.Locked(() =>
   {
      if(!_queues.TryGetValue(peer, out var queue))
         _queues.Add(peer, queue = new PeerQueue(peer, isAwaitingDiscovery: false, disableOfflineQueueing: _unqueuedPeers.Contains(peer)));
      return queue;
   });

   internal IReadOnlyList<EndpointId> PeersAwaitingDiscovery =>
      _monitor.Locked(() => (IReadOnlyList<EndpointId>)[.._queues.Values.Where(queue => queue.IsAwaitingDiscovery).Select(queue => queue.PeerId)]);

   internal PeerQueue GetConnectedPeerQueue(EndpointInformation advertisement)
   {
      var queue = GetOrCreateQueue(advertisement.Id);

      if(queue.IsAwaitingDiscovery)
         queue.FilterHeldTeventsOnDiscovery(new KnownPeer(advertisement.Id, advertisement.HandledTessageTypes, _typeMap), _tessagesInFlightTracker);
      return queue;
   }

   public void Dispose() => _monitor.Locked(() =>
   {
      foreach(var queue in _queues.Values)
         queue.Dispose();
      _queues.Clear();
   });
}
