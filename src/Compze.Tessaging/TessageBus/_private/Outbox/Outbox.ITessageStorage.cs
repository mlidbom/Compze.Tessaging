using Compze.Tessaging.Endpoints;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging.Peers;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus._private.Outbox;

// ReSharper disable once ClassCannotBeInstantiated False positive: Outbox..cs creates the instance.
partial class Outbox
{
   public interface ITessageStorage
   {
      TransportTessage.Outgoing CreateWireRepresentation(ITessage tessage, TessageId deduplicationId);

      void SaveTessage(TransportTessage.Outgoing tessage, IReadOnlyList<EndpointId> receiverEndpointIds, ITessagingSqlLayer.HeldDeliveries? heldDeliveries = null);

      Task SaveTessageAsync(TransportTessage.Outgoing tessage, IReadOnlyList<EndpointId> receiverEndpointIds, ITessagingSqlLayer.HeldDeliveries? heldDeliveries = null);

      Task<long> GetDeliveryStreamPredecessorSequenceNumberAsync(EndpointId receiverId, long sequenceNumber, CancellationToken cancellationToken);

      Task MarkAsReceivedAsync(IReadOnlyList<TessageId> tessageIds, EndpointId receiverId);

      Task<int> DeleteReceivedTessagesExceptRequiredPredecessorsAsync(EndpointId receiverId, int maxCount, CancellationToken cancellationToken);
      Task<bool> TryMarkStrandedTessageAsReceivedAsync(EndpointId receiverId, long sequenceNumber, CancellationToken cancellationToken);
      Task RecordDeliveryFailureAsync(TessageId tessageId, EndpointId receiverId, Exception? exception, CancellationToken cancellationToken);

      Task<IReadOnlyList<ITessagingSqlLayer.UndeliveredTessage>> GetUndeliveredTessagesForEndpointAsync(EndpointId endpointId, CancellationToken cancellationToken);

      Task MarkUndeliveredTessagesAsStrandedAsync(EndpointId endpointId, IReadOnlyList<TessageId> tessageIds, CancellationToken cancellationToken);

      Task<NumberingRoundResult> NumberCommittedTessagesAsync(int maxCount, CancellationToken cancellationToken);

      Task ResolveHeldTeventsAsync(KnownPeer peer, CancellationToken cancellationToken);

      Task<IReadOnlyList<(EndpointId PeerId, long Count)>> StartAsync();
   }
}
