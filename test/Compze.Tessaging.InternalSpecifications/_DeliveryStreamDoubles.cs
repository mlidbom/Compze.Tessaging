using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Peers;
using Compze.Tessaging.TessageBus._private.BestEffortDelivery;
using Compze.Tessaging.TessageBus._private.Outbox;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.TessagesInFlight;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;

namespace Compze.Tessaging.InternalSpecifications;

static class DeliveryStreamConnection
{
   internal static async Task<TessagingConnection> CreateAsync(ExactlyOnceEndpoint sender, EndpointAddress address, ITransportMessagePoster poster,
                                                               IEndpointInformationQueryTransport discovery, BestEffortTeventQueues queues,
                                                               Outbox.ITessageStorage? storage = null, ITessagesInFlightTracker? tracker = null) =>
      new(tracker ?? new NullOpTessagesInFlightTracker(), address, await discovery.GetAsync(new EndpointInformationQuery(), RequestDestination.ForAnyInstanceAt(address)), poster, discovery,
          new TessagingConnection.BestEffortDeliveryStream.Factory(queues, sender.ServiceLocator.Resolve<BestEffortAttachments>()),
          storage == null ? null : new TessagingConnection.ExactlyOnceDeliveryStream.Factory(storage, sender.ServiceLocator.Resolve<Outbox.Numbering>(), sender.ServiceLocator.Resolve<Outbox.Cleanup>()), sender.ServiceLocator.Resolve<ITaskRunner>());
}

sealed class CallbackTransportMessagePoster : ITransportMessagePoster
{
   readonly Func<TransportTessage.Outgoing, RequestDestination, CancellationToken, Task>? _postBestEffortTevent;
   readonly Func<IReadOnlyList<(TransportTessage.Outgoing Tessage, long PredecessorSequenceNumber)>, RequestDestination, CancellationToken, Task>? _postExactlyOnceTessages;

   CallbackTransportMessagePoster(Func<TransportTessage.Outgoing, RequestDestination, CancellationToken, Task>? postBestEffortTevent,
                                  Func<IReadOnlyList<(TransportTessage.Outgoing Tessage, long PredecessorSequenceNumber)>, RequestDestination, CancellationToken, Task>? postExactlyOnceTessages)
   {
      _postBestEffortTevent = postBestEffortTevent;
      _postExactlyOnceTessages = postExactlyOnceTessages;
   }

   internal static CallbackTransportMessagePoster ForBestEffortTevents(Func<TransportTessage.Outgoing, RequestDestination, CancellationToken, Task> post) => new(post, null);

   internal static CallbackTransportMessagePoster ForExactlyOnceTessages(Func<IReadOnlyList<(TransportTessage.Outgoing Tessage, long PredecessorSequenceNumber)>, RequestDestination, CancellationToken, Task> post) => new(null, post);

   public Task PostAsync(TransportTessage.Outgoing bestEffortTevent, RequestDestination destination, CancellationToken cancellationToken) =>
      _postBestEffortTevent._assert().NotNull()(bestEffortTevent, destination, cancellationToken);

   public Task PostAsync(IReadOnlyList<(TransportTessage.Outgoing Tessage, long PredecessorSequenceNumber)> exactlyOnceTessages, RequestDestination destination, CancellationToken cancellationToken) =>
      _postExactlyOnceTessages._assert().NotNull()(exactlyOnceTessages, destination, cancellationToken);
}

sealed class OutboxStorage : Outbox.ITessageStorage
{
   readonly Outbox.ITessageStorage _inner;

   internal OutboxStorage(Outbox.ITessageStorage inner) => _inner = inner;

   internal Func<IReadOnlyList<TessageId>, EndpointId, Task>? MarkAsReceivedOverride { get; init; }

   internal Func<IReadOnlyList<ITessagingSqlLayer.UndeliveredTessage>, IReadOnlyList<ITessagingSqlLayer.UndeliveredTessage>>? BacklogFilter { get; init; }

   internal Func<Task<int>>? DeleteReceivedOverride { get; init; }

   public Task MarkAsReceivedAsync(IReadOnlyList<TessageId> ids, EndpointId peer) => MarkAsReceivedOverride?.Invoke(ids, peer) ?? _inner.MarkAsReceivedAsync(ids, peer);

   public async Task<IReadOnlyList<ITessagingSqlLayer.UndeliveredTessage>> GetUndeliveredTessagesForEndpointAsync(EndpointId peer, CancellationToken cancellationToken)
   {
      var backlog = await _inner.GetUndeliveredTessagesForEndpointAsync(peer, cancellationToken);
      return BacklogFilter?.Invoke(backlog) ?? backlog;
   }

   public Task<int> DeleteReceivedTessagesExceptRequiredPredecessorsAsync(EndpointId peer, int maxCount, CancellationToken cancellationToken) =>
      DeleteReceivedOverride?.Invoke() ?? _inner.DeleteReceivedTessagesExceptRequiredPredecessorsAsync(peer, maxCount, cancellationToken);
   public Task<bool> TryMarkStrandedTessageAsReceivedAsync(EndpointId peer, long sequence, CancellationToken cancellationToken) => _inner.TryMarkStrandedTessageAsReceivedAsync(peer, sequence, cancellationToken);
   public Task<IReadOnlyList<(EndpointId PeerId, long Count)>> StartAsync() => _inner.StartAsync();
   public Task ResolveHeldTeventsAsync(KnownPeer peer, CancellationToken cancellationToken) => _inner.ResolveHeldTeventsAsync(peer, cancellationToken);
   public TransportTessage.Outgoing CreateWireRepresentation(ITessage tessage, TessageId deduplicationId) => _inner.CreateWireRepresentation(tessage, deduplicationId);
   public void SaveTessage(TransportTessage.Outgoing tessage, IReadOnlyList<EndpointId> peers, ITessagingSqlLayer.HeldDeliveries? heldDeliveries = null) => _inner.SaveTessage(tessage, peers, heldDeliveries);
   public Task SaveTessageAsync(TransportTessage.Outgoing tessage, IReadOnlyList<EndpointId> peers, ITessagingSqlLayer.HeldDeliveries? heldDeliveries = null) => _inner.SaveTessageAsync(tessage, peers, heldDeliveries);
   public Task<long> GetDeliveryStreamPredecessorSequenceNumberAsync(EndpointId peer, long sequence, CancellationToken cancellationToken) => _inner.GetDeliveryStreamPredecessorSequenceNumberAsync(peer, sequence, cancellationToken);
   public Task RecordDeliveryFailureAsync(TessageId id, EndpointId peer, Exception? failure, CancellationToken cancellationToken) => _inner.RecordDeliveryFailureAsync(id, peer, failure, cancellationToken);
   public Task MarkUndeliveredTessagesAsStrandedAsync(EndpointId peer, IReadOnlyList<TessageId> ids, CancellationToken cancellationToken) => _inner.MarkUndeliveredTessagesAsStrandedAsync(peer, ids, cancellationToken);
   public Task<Outbox.NumberingRoundResult> NumberCommittedTessagesAsync(int maxCount, CancellationToken cancellationToken) => _inner.NumberCommittedTessagesAsync(maxCount, cancellationToken);
}
