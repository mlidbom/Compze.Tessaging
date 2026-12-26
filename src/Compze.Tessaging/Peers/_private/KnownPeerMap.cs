using Compze.Internals.SystemBX.CollectionsBX.GenericBX;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageTypes;
using Compze.Threading;

namespace Compze.Tessaging.Peers._private;

class KnownPeerMap
{
   readonly IMonitor _monitor = IMonitor.New();
   IReadOnlyDictionary<EndpointId, KnownPeer> _peers = new Dictionary<EndpointId, KnownPeer>();
   readonly HashSet<EndpointId> _advertisedPeerIds = [];

   internal void AddOrUpdate(KnownPeer peer) => _monitor.Locked(() =>
   {
      _peers = _peers.SetInCopy(peer.Id, peer);
      _advertisedPeerIds.Add(peer.Id);
   });

   ///<returns>Null also for a known peer that has not advertised since this endpoint started.</returns>
   internal KnownPeer? FindAdvertisedPeer(EndpointId peerId) => _monitor.Locked(() => _advertisedPeerIds.Contains(peerId) ? _peers[peerId] : null);

   internal KnownPeer? Find(EndpointId peerId) => _monitor.Locked(() => _peers.GetValueOrDefault(peerId));

   internal void Load(IEnumerable<KnownPeer> peers) => _monitor.Locked(() => _peers = peers.ToDictionary(peer => peer.Id));

   internal IReadOnlyList<KnownPeer> Peers => _monitor.Locked(() => (IReadOnlyList<KnownPeer>)[.._peers.Values]);

   internal IReadOnlyList<EndpointId> GetSubscriberIds(IPublisherTevent<IRemotableTevent> wrappedTevent) =>
      _monitor.Locked(() => (IReadOnlyList<EndpointId>)[.._peers.Values.Where(peer => peer.IsSubscribedTo(wrappedTevent)).Select(peer => peer.Id)]);

   internal TeventReceivers GetTeventReceivers(IPublisherTevent<IRemotableTevent> wrappedTevent, IReadOnlySet<EndpointId> requiredPeerIds) =>
      _monitor.Locked(() =>
      {
         var subscriberIds = GetSubscriberIds(wrappedTevent);
         return new TeventReceivers(subscriberIds, [..requiredPeerIds.Where(it => !_advertisedPeerIds.Contains(it) && !subscriberIds.Contains(it))]);
      });

   internal IReadOnlyList<EndpointId> GetHandlerIds(Type tessageType) =>
      _monitor.Locked(() => (IReadOnlyList<EndpointId>)[.._peers.Values.Where(peer => peer.CanHandle(tessageType)).Select(peer => peer.Id)]);
}
