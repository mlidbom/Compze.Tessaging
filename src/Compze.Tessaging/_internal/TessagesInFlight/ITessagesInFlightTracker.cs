using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Engine._private;
using Compze.Threading;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.TessagesInFlight;

namespace Compze.Tessaging._internal.TessagesInFlight;

interface ITessagesInFlightTracker
{
    Task AwaitNoTessagesInFlightAsync(WaitTimeout? timeoutOverride);

    void ExactlyOnceBacklogLoadStarted();

    void ExactlyOnceBacklogLoadFinished();

    void ConnectionInstallationStarted(EndpointId peerId);

    void ConnectionInstallationFinished(EndpointId peerId);

    void OutboxNumberingRoundRequested();

    void OutboxNumberingRoundEnded();

    void BestEffortDeliveryQueued(TransportTessage.Outgoing transportTessage, EndpointId remoteEndpointId);

    void BestEffortDeliveryEnded(TransportTessage.Outgoing transportTessage, EndpointId remoteEndpointId);

    void ExactlyOnceDeliveryQueued(TransportTessage.Outgoing transportTessage, EndpointId receiverId, TessageHolderStep deliveryStreamStep);

    void ExactlyOnceDeliveryCompleted(TransportTessage.Outgoing transportTessage, EndpointId receiverId);

    void EnqueuedForHandling(TransportTessage.Incoming tessage, EndpointId handlingEndpointId, TessageHolderStep? handlingStep);

    void HandlingEnded(TransportTessage.Incoming tessage, EndpointId handlingEndpointId, Exception? exception);

    void HandlingAttemptFailed(TransportTessage.Incoming tessage, EndpointId handlingEndpointId, Exception exception);

    void TeventObservationQueued(Type wrapperTeventType);
    void TeventObservationDispatched(Type wrapperTeventType);
}
