using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.Discovery._private;
using Compze.Tessaging.Peers._internal;

namespace Compze.Tessaging._private.Routing;

///<summary>An endpoint's one router: it routes tueries and typermedia tommands, as every <see cref="ITypermediaRouter"/> does, and maintains the connections<br/>
/// that tevents and exactly-once tommands are delivered over.</summary>
interface ITessagingRouter : ITypermediaRouter
{
    ///<summary>Maintains connections to registered endpoints other than <paramref name="ownAddress"/>.<br/>
    /// A new address for the same endpoint replaces the connection. The outbox retains pending deliveries<br/>
    /// for that endpoint while it is offline. Local sends use the handler map and never cross the wire.</summary>
    /// <remarks>Every registered address has been connected to, or has failed to be, before this method returns. A null <paramref name="endpointRegistry"/><br/>
    /// disables discovery. When two instances of the same best-effort endpoint discover each other, the older<br/>
    /// instance stops and the newer repeats <paramref name="ownAnnouncement"/>.</remarks>
    Task StartMaintainingConnectionsAsync(IEndpointRegistry? endpointRegistry, EndpointAddress ownAddress, EndpointAddressAnnouncement ownAnnouncement, CancellationToken cancellationToken);

    ///<summary>Stops the router: it discovers and connects to no endpoint any more.</summary>
    ///<remarks>Until <see cref="ITypermediaRouter.CloseTypermediaRoutes"/>, it returns the routes that were live as it stopped, so that work the endpoint's<br/>
    /// stop waits for can still call the endpoints that were connected. The connections that carry the calls stay open until the endpoint's container is<br/>
    /// disposed.</remarks>
    void Stop();
    void StartDelivery();
    Task StopDeliveryAsync(Action<string> reportStopPhase);

    ///<summary>Finds a live handler connection for <paramref name="tommandType"/> or returns null.<br/>
    /// A send may still bind to a sole known offline handler via <see cref="IPeerRegistry.GetHandlerIds"/>.</summary>
    ///<remarks>Once the router has stopped, it returns the connection that was live then: a send from a handler that the endpoint's<br/>
    /// stop waits for binds to the same receiver as before the stop, and the endpoint's next start delivers the tommand.</remarks>
    ITessagingInboxConnection? FindLiveHandlerConnection(Type tommandType);
}
