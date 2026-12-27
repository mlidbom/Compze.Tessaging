using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.Discovery._private;

namespace Compze.Tessaging._private.Routing;

interface ITessagingRouter : ITypermediaRouter
{
    Task StartMaintainingConnectionsAsync(IEndpointRegistry? endpointRegistry, EndpointAddress ownAddress, EndpointAddressAnnouncement ownAnnouncement, CancellationToken cancellationToken);

    ///<summary>Does not stop discovery and delivery, which <see cref="StopDeliveryAsync"/> does.</summary>
    void Stop();
    void StartDelivery();
    Task StopDeliveryAsync(Action<string> reportStopPhase);

    IReadOnlyList<EndpointId> GetConnectedTommandHandlerIds(Type tommandType);
}
