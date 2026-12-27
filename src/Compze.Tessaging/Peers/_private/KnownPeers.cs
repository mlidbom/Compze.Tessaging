using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Peers._internal;

namespace Compze.Tessaging.Peers._private;

static class KnownPeersRegistrar
{
   public static IComponentRegistrar KnownPeers(this IComponentRegistrar registrar)
      => registrar.Register(Singleton.For<IKnownPeers>()
                                     .CreatedBy((IPeerRegistry peerRegistry) => new KnownPeers(peerRegistry)));
}

class KnownPeers : IKnownPeers
{
   readonly IPeerRegistry _peerRegistry;

   internal KnownPeers(IPeerRegistry peerRegistry) => _peerRegistry = peerRegistry;

   public IReadOnlyList<KnownPeer> Peers => _peerRegistry.Peers;
}
