using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging._internal.SqlLayer;
using Compze.TypeIdentifiers;
using Compze.Tessaging.Peers._internal;

namespace Compze.Tessaging.Peers._private;

static class PeerRegistryRegistrar
{
   ///<summary>The registry is durable only if <see cref="ITessagingSqlLayer.IPeerRegistrySqlLayer"/> is already registered.</summary>
   public static IComponentRegistrar PeerRegistry(this IComponentRegistrar registrar)
      => registrar.IsRegistered<ITessagingSqlLayer.IPeerRegistrySqlLayer>()
            //The map is registered separately, because the outbox's numbering reads it too, and the registry's observers depend
            //on the outbox.
            ? registrar.Register(Singleton.For<KnownPeerMap>().CreatedBy(() => new KnownPeerMap()),
                                 Singleton.For<IPeerRegistry>()
                                          .CreatedBy((ITessagingSqlLayer.IPeerRegistrySqlLayer sqlLayer, ITypeMap typeMap, KnownPeerMap knownPeers, IComponentSet<IPeerLifecycleObserver> lifecycleObservers) => new DurablePeerRegistry(sqlLayer, typeMap, knownPeers, [..lifecycleObservers])))
            : registrar.Register(Singleton.For<IPeerRegistry>()
                                          .CreatedBy((ITypeMap typeMap, IComponentSet<IPeerLifecycleObserver> lifecycleObservers) => new ProcessLifetimePeerRegistry(typeMap, [..lifecycleObservers])));
}
