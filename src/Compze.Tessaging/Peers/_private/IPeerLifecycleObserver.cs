using Compze.Threading.Tasks;
using Compze.Tessaging.Peers._internal;

namespace Compze.Tessaging.Peers._private;

interface IPeerLifecycleObserver
{
   Task PeerDiscoveredAsync(KnownPeer peer, CancellationToken cancellationToken);

   Task<bool> PeerAdvertisementReplacedAsync(KnownPeer previous, KnownPeer current, CancellationToken cancellationToken);

   Task AdvertisementInEffectAsync(KnownPeer peer, CancellationToken cancellationToken);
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
               cancellationToken = CancellationToken.None; //Finish recording the advertisement whose consequences have already committed.
         }
         return cancellationToken;
      }

      internal async Task NotifyAdvertisementInEffectAsync(KnownPeer peer, CancellationToken cancellationToken)
      {
         foreach(var observer in @this) await observer.AdvertisementInEffectAsync(peer, cancellationToken).caf();
      }
   }
}
