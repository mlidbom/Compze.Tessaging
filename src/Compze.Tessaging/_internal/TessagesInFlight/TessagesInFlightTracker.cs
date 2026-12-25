using System.Diagnostics;
using System.Globalization;
using Compze.Internals.Contracts;
using Compze.SystemBX.CollectionsBX.GenericBX;
using Compze.Threading.Tasks;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._private.TessagesInFlight;
using Compze.Tessaging._private.Transport;
using Compze.Threading;
using Compze.Threading.Exceptions;
using Compze.Threading.ResourceAccess;

namespace Compze.Tessaging._internal.TessagesInFlight;

class TessagesInFlightTracker : ITessagesInFlightTracker
{
   readonly IAwaitableThreadShared<TrackerState> _state = IAwaitableThreadShared.New(new TrackerState());

   public IReadOnlyList<Exception> GetUnobservedHandlingExceptions() => _state.Read(it => it.GetUnobservedHandlingExceptions());

   public async Task<HandlingFailure> AwaitHandlingFailureAsync(Type tessageType, WaitTimeout timeout)
   {
      try
      {
         return await _state.UpdateWhenAsync(it => it.HasUnobservedHandlingFailure(tessageType),
                                                      it => it.RemoveFirstUnobservedHandlingFailure(tessageType),
                                                      timeout: timeout).caf();
      }
      catch(ConditionWaitTimeoutException e)
      {
         throw _state.Read(it => new AwaitHandlingFailureTimeoutException(innerException: e, awaitedTessageType: tessageType, timeout: timeout,
                                                                                    unobservedHandlingFailures: it.GetUnobservedHandlingFailures(), tessagesInFlight: it.GetTessagesInFlight()));
      }
   }

   public async Task AwaitNoTessagesInFlightAsync(WaitTimeout? timeoutOverride)
   {
      try
      {
         await _state.AwaitAsync(it => it.HasNoTessagesInFlight(), timeout: timeoutOverride ?? WaitTimeout.Seconds(10)).caf();
      }
      catch(ConditionWaitTimeoutException e)
      {
         throw _state.Read(it => new AwaitNoTessagesInFlightTimeoutException(innerException: e, tessagesInFlight: it.GetTessagesInFlight(), pendingObservations: it.GetPendingObservations(), pendingBacklogLoads: it.PendingBacklogLoads, pendingOutboxNumberingRounds: it.PendingOutboxNumberingRounds,
                                                                                      pendingConnectionPeerIds: [..it.PendingConnectionPeerIds]));
      }
   }

   public void ExactlyOnceBacklogLoadStarted() => _state.Update(it => it.PendingBacklogLoads++);
   public void ExactlyOnceBacklogLoadFinished() => _state.Update(it => it.PendingBacklogLoads--);
   public void ConnectionInstallationStarted(EndpointId peerId) => _state.Update(it => it.PendingConnectionPeerIds.Add(peerId));
   public void ConnectionInstallationFinished(EndpointId peerId) => _state.Update(it => State.Assert(it.PendingConnectionPeerIds.Remove(peerId)));
   public void OutboxNumberingRoundRequested() => _state.Update(it => it.PendingOutboxNumberingRounds++);
   public void OutboxNumberingRoundEnded() => _state.Update(it => it.PendingOutboxNumberingRounds--);

   public void BestEffortDeliveryQueued(TransportTessage.Outgoing transportTessage, EndpointId remoteEndpointId) =>
      _state.Update(it => it.BestEffortDeliveryQueued(transportTessage, remoteEndpointId));

   public void BestEffortDeliveryEnded(TransportTessage.Outgoing transportTessage, EndpointId remoteEndpointId) =>
      _state.Update(it => it.DeliveryEnded(transportTessage, remoteEndpointId));

   public void ExactlyOnceDeliveryQueued(TransportTessage.Outgoing transportTessage, EndpointId receiverId, TessageHolderStep deliveryStreamStep) =>
      _state.Update(it => it.ExactlyOnceDeliveryQueued(transportTessage, receiverId, deliveryStreamStep));

   public void ExactlyOnceDeliveryCompleted(TransportTessage.Outgoing transportTessage, EndpointId receiverId) =>
      _state.Update(it => it.DeliveryEnded(transportTessage, receiverId));

   public void EnqueuedForHandling(TransportTessage.Incoming tessage, EndpointId handlingEndpointId, TessageHolderStep? handlingStep) =>
      _state.Update(it => it.EnqueuedForHandling(tessage, handlingEndpointId, handlingStep));

   public void HandlingEnded(TransportTessage.Incoming tessage, EndpointId handlingEndpointId, Exception? exception) =>
      _state.Update(it => it.HandlingEnded(tessage, handlingEndpointId, exception));

   public void HandlingAttemptFailed(TransportTessage.Incoming tessage, EndpointId handlingEndpointId, Exception exception) =>
      _state.Update(it => it.HandlingAttemptFailed(tessage, handlingEndpointId, exception));

   public void TeventObservationQueued(Type wrapperTeventType) => _state.Update(it => it.TeventObservationQueued(wrapperTeventType));

   public void TeventObservationDispatched(Type wrapperTeventType) => _state.Update(it => it.TeventObservationDispatched(wrapperTeventType));

   public class InFlightTessage
   {
      public required TessageId TessageId { get; init; }
      public required string TypeName { get; init; }
      public required string Body { get; init; }
      internal required bool IsBestEffort { get; init; }

      internal Dictionary<EndpointId, PendingOperation> PendingDeliveries { get; } = [];

      internal Dictionary<EndpointId, PendingOperation> PendingHandlers { get; } = [];

      internal Dictionary<EndpointId, Exception> LastHandlingAttemptFailures { get; } = [];

      internal bool IsInFlight => PendingDeliveries.Count > 0 || PendingHandlers.Count > 0;
   }

   internal sealed class PendingOperation
   {
      readonly DateTime _startedUtc = DateTime.UtcNow;
      readonly long _startTimestamp = Stopwatch.GetTimestamp();
      readonly TessageHolderStep? _holderStep;

      internal PendingOperation(TessageHolderStep? holderStep) => _holderStep = holderStep;

      internal string Describe(TessageId tessageId)
      {
         var startDescription = string.Create(CultureInfo.InvariantCulture, $"since {_startedUtc:HH:mm:ss.fff} UTC, {Stopwatch.GetElapsedTime(_startTimestamp).TotalSeconds:F1} s ago");
         return _holderStep == null ? startDescription : $"{startDescription}: {_holderStep.Describe(tessageId)}";
      }
   }

   internal class HandlingFailure
   {
      readonly Type _transportTessageType;

      readonly Type? _applicationTessageType;

      internal HandlingFailure(TransportTessage.Incoming tessage, EndpointId endpointId, Exception exception)
      {
         _transportTessageType = tessage.TessageTypeId.Type;
         _applicationTessageType = tessage.DeserializedApplicationTessage?.GetType();
         EndpointId = endpointId;
         Exception = exception;
      }

      internal EndpointId EndpointId { get; }

      internal Exception Exception { get; }

      internal string TessageTypeName => (_applicationTessageType ?? _transportTessageType).GetFullNameCompilable();

      internal bool MatchesTessageType(Type tessageType) =>
         _applicationTessageType?.IsAssignableTo(tessageType) == true
      || GetRoutingType(tessageType).IsAssignableFrom(_transportTessageType);

      static Type GetRoutingType(Type tessageType) => tessageType.Is<ITevent>() ? PublisherTevent.GetWrapperInterfaceType(tessageType) : tessageType;
   }

   class TrackerState
   {
      readonly Dictionary<TessageId, InFlightTessage> _trackedTessages = [];

      internal int PendingBacklogLoads;
      internal int PendingOutboxNumberingRounds;
      internal readonly List<EndpointId> PendingConnectionPeerIds = [];
      readonly Dictionary<Type, int> _pendingObservationsByWrapperTeventType = [];

      readonly List<HandlingFailure> _unobservedHandlingFailures = [];

      internal IReadOnlyList<HandlingFailure> GetUnobservedHandlingFailures() => [.._unobservedHandlingFailures];

      internal IReadOnlyList<Exception> GetUnobservedHandlingExceptions() => [.._unobservedHandlingFailures.Select(it => it.Exception)];

      internal bool HasUnobservedHandlingFailure(Type tessageType) => _unobservedHandlingFailures.Any(it => it.MatchesTessageType(tessageType));

      internal HandlingFailure RemoveFirstUnobservedHandlingFailure(Type tessageType)
      {
         var failure = _unobservedHandlingFailures.First(it => it.MatchesTessageType(tessageType));
         _unobservedHandlingFailures.Remove(failure);
         return failure;
      }

      internal void BestEffortDeliveryQueued(TransportTessage.Outgoing transportTessage, EndpointId remoteEndpointId) =>
         GetOrAddTessage(transportTessage).PendingDeliveries.Add(remoteEndpointId, new PendingOperation(holderStep: null));

      internal void ExactlyOnceDeliveryQueued(TransportTessage.Outgoing transportTessage, EndpointId receiverId, TessageHolderStep deliveryStreamStep) =>
         GetOrAddTessage(transportTessage).PendingDeliveries.TryAdd(receiverId, new PendingOperation(deliveryStreamStep));

      internal void DeliveryEnded(TransportTessage.Outgoing transportTessage, EndpointId receiverId) =>
         State.Assert(_trackedTessages[transportTessage.TessageId].PendingDeliveries.Remove(receiverId));

      internal void EnqueuedForHandling(TransportTessage.Incoming tessage, EndpointId handlingEndpointId, TessageHolderStep? handlingStep) =>
         GetOrAddTessage(tessage).PendingHandlers[handlingEndpointId] = new PendingOperation(handlingStep);

      internal void HandlingEnded(TransportTessage.Incoming tessage, EndpointId handlingEndpointId, Exception? exception)
      {
         if(exception != null)
         {
            _unobservedHandlingFailures.Add(new HandlingFailure(tessage, handlingEndpointId, exception));
         }

         var inFlightTessage = _trackedTessages[tessage.TessageId];
         inFlightTessage.PendingHandlers.Remove(handlingEndpointId);
         inFlightTessage.LastHandlingAttemptFailures.Remove(handlingEndpointId);
      }

      internal void HandlingAttemptFailed(TransportTessage.Incoming tessage, EndpointId handlingEndpointId, Exception exception) =>
         _trackedTessages[tessage.TessageId].LastHandlingAttemptFailures[handlingEndpointId] = exception;

      internal void TeventObservationQueued(Type wrapperTeventType) =>
         _pendingObservationsByWrapperTeventType[wrapperTeventType] = _pendingObservationsByWrapperTeventType.GetValueOrDefault(wrapperTeventType) + 1;

      internal void TeventObservationDispatched(Type wrapperTeventType)
      {
         var remaining = _pendingObservationsByWrapperTeventType[wrapperTeventType] - 1;
         if(remaining == 0)
            _pendingObservationsByWrapperTeventType.Remove(wrapperTeventType);
         else
            _pendingObservationsByWrapperTeventType[wrapperTeventType] = remaining;
      }

      internal bool HasNoTessagesInFlight() => PendingBacklogLoads == 0
                                         && PendingOutboxNumberingRounds == 0
                                         && PendingConnectionPeerIds.Count == 0
                                         && _pendingObservationsByWrapperTeventType.Count == 0
                                         && !_trackedTessages.Values.Any(it => it.IsInFlight);

      internal IReadOnlyList<InFlightTessage> GetTessagesInFlight() => [.._trackedTessages.Values.Where(it => it.IsInFlight)];

      internal IReadOnlyDictionary<string, int> GetPendingObservations() =>
         _pendingObservationsByWrapperTeventType.ToDictionary(it => it.Key.FullName ?? it.Key.Name, it => it.Value);

      InFlightTessage GetOrAddTessage(TransportTessage.Outgoing transportTessage) =>
         _trackedTessages.GetOrAdd(transportTessage.TessageId,
                                   () => new InFlightTessage
                                         {
                                            TessageId = transportTessage.TessageId,
                                            IsBestEffort = transportTessage.TessageTypeEnum == TransportTessageType.BestEffortTevent,
                                            TypeName = transportTessage.Type.CanonicalString,
                                            Body = transportTessage.Body
                                         });

      InFlightTessage GetOrAddTessage(TransportTessage.Incoming tessage) =>
         _trackedTessages.GetOrAdd(tessage.TessageId,
                                   () => new InFlightTessage
                                         {
                                            TessageId = tessage.TessageId,
                                            IsBestEffort = tessage.TessageTypeEnum == TransportTessageType.BestEffortTevent,
                                            TypeName = tessage.TessageTypeId.CanonicalString,
                                            Body = tessage.Body
                                         });
   }
}
