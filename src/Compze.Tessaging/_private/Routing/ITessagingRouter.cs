using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.Discovery._private;

namespace Compze.Tessaging._private.Routing;

interface ITessagingRouter : ITypermediaRouter
{
    Task StartMaintainingConnectionsAsync(IEndpointRegistry? endpointRegistry, EndpointAddress ownAddress, EndpointAddressAnnouncement ownAnnouncement, CancellationToken cancellationToken);

    void Stop();
    void StartDelivery();
    Task StopDeliveryAsync(Action<string> reportStopPhase);

    ITessagingInboxConnection? FindLiveHandlerConnection(Type tommandType);
}
