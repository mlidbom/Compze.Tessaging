using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Peers._private;

using Compze.Tessaging._private.Transport.Advertisement;

namespace Compze.Tessaging.Peers._internal;

interface IPeerRegistry
{
   Task RecordAdvertisementAsync(EndpointInformation advertisement, CancellationToken cancellationToken);

   IReadOnlyList<KnownPeer> Peers { get; }

   IReadOnlyList<EndpointId> GetSubscriberIds(IPublisherTevent<IRemotableTevent> wrappedTevent);

   TeventReceivers GetTeventReceivers(IPublisherTevent<IRemotableTevent> wrappedTevent, IReadOnlySet<EndpointId> requiredPeerIds);

   IReadOnlyList<EndpointId> GetHandlerIds(Type tessageType);

   Task StartAsync(CancellationToken cancellationToken);
}
