using Compze.Threading.Tasks;

namespace Compze.Tessaging.Peers._private;

interface IPeerLifecycleObserver
{
   Task PeerDiscoveredAsync(KnownPeer peer, CancellationToken cancellationToken);

   Task<bool> PeerAdvertisementReplacedAsync(KnownPeer previous, KnownPeer current, CancellationToken cancellationToken);

   Task AdvertisementAppliedAsync(KnownPeer peer, CancellationToken cancellationToken);
}

static class PeerLifecycleObserverMI
{
   extension(IReadOnlyList<IPeerLifecycleObserver> @this)
   {
      internal async Task<CancellationToken> NotifyAdvertisementRecordedAsync(KnownPeer? previous, KnownPeer current, CancellationToken cancellationToken)
      {
         foreach(var observer in @this)
         {
            if(previous == null) await observer.PeerDiscoveredAsync(current, cancellationToken).caf();
            else if(await observer.PeerAdvertisementReplacedAsync(previous, current, cancellationToken).caf())
               cancellationToken = CancellationToken.None; //The consequences of the advertisement have already been committed, so storing it must not be cancelled.
         }
         return cancellationToken;
      }

      internal async Task NotifyAdvertisementAppliedAsync(KnownPeer peer, CancellationToken cancellationToken)
      {
         foreach(var observer in @this) await observer.AdvertisementAppliedAsync(peer, cancellationToken).caf();
      }
   }
}
