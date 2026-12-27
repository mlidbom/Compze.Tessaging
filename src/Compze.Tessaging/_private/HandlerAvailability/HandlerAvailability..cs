using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Exceptions;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.Peers._internal;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging.TessageTypes;
using Compze.Threading;

namespace Compze.Tessaging._private.HandlerAvailability;

static class HandlerAvailabilityRegistrar
{
   internal static IComponentRegistrar HandlerAvailability(this IComponentRegistrar registrar)
      => registrar.Register(Singleton.For<IHandlerAvailability>().CreatedBy(
            (ITessagingRouter router, IPeerRegistry peerRegistry, TessageHandlerMap handlerMap, HandlerAvailabilityTimeout timeout, TimeProvider clock)
               => new HandlerAvailability(router, peerRegistry, handlerMap, timeout, clock)));
}

#pragma warning disable CA1724 // Type name intentionally matches namespace concept
partial class HandlerAvailability : IHandlerAvailability
{
   readonly ITessagingRouter _router;
   readonly IPeerRegistry _peerRegistry;
   readonly TessageHandlerMap _handlerMap;
   readonly HandlerAvailabilityTimeout _timeout;
   readonly TypermediaRouteWaitFactory _typermediaRouteWaitFactory;

   internal HandlerAvailability(ITessagingRouter router, IPeerRegistry peerRegistry, TessageHandlerMap handlerMap, HandlerAvailabilityTimeout timeout, TimeProvider clock)
   {
      _router = router;
      _peerRegistry = peerRegistry;
      _handlerMap = handlerMap;
      _timeout = timeout;
      _typermediaRouteWaitFactory = new TypermediaRouteWaitFactory(router, timeout, clock, HandlerWaitEndReason.EndpointStop);
   }

   public ITypermediaRouteWait CreateTypermediaRouteWait(ITypermediaTessage tessage) => _typermediaRouteWaitFactory.Create(tessage);

   public EndpointId AwaitBindableReceiver(Type tommandType, CancellationToken cancellationToken)
   {
      var binding = new ReceiverBinding(this, tommandType);
      _router.TryAwaitRoutingCondition(binding.IsSettled, new WaitTimeout(_timeout.Duration), cancellationToken);
      return binding.GetReceiverIdOrThrow();
   }

   public async Task<EndpointId> AwaitBindableReceiverAsync(Type tommandType, CancellationToken cancellationToken)
   {
      var binding = new ReceiverBinding(this, tommandType);
      await _router.TryAwaitRoutingConditionAsync(binding.IsSettled, new WaitTimeout(_timeout.Duration), cancellationToken).caf();
      return binding.GetReceiverIdOrThrow();
   }

   HandlerWaitEndReason GetWaitEndReason(bool isEndpointStopping) => isEndpointStopping ? HandlerWaitEndReason.EndpointStop : HandlerWaitEndReason.FromTimeout(_timeout.Duration);

   public async Task AwaitHandlersAsync(ReadinessTypes readinessTypes, TimeSpan? timeout, CancellationToken cancellationToken)
   {
      var effectiveTimeout = timeout ?? _timeout.Duration;
      List<Type> unavailableTypes = [];
      if(await _router.TryAwaitRoutingConditionAsync(
            () => (unavailableTypes = [..readinessTypes.Types.Where(tessageType => !IsHandlerAvailable(tessageType))]).Count == 0,
            new WaitTimeout(effectiveTimeout),
            cancellationToken).caf())
         return;

      throw new EndpointNotReadyException(
         $"The endpoint's handler-availability timeout expired (waited {effectiveTimeout.TotalSeconds:0.###}s) before the endpoint could reach a handler for each awaited type. Types without an available handler: "
         + string.Join("; ", unavailableTypes.Select(DescribeHandlerUnavailability)));
   }

   bool IsHandlerAvailable(Type tessageType) =>
      _handlerMap.HasTommandOrTueryHandler(tessageType) || IsRemoteHandlerAvailable(tessageType);

   bool IsRemoteHandlerAvailable(Type tessageType)
   {
      State.Assert(!_router.IsStopRequested, () => "The endpoint is stopping, so it no longer waits for other endpoints to connect, and its readiness cannot be awaited.");
      return tessageType.Is<IAtLeastOnceTommand>()
                ? HasBindableReceiver(tessageType)
                : HasUnambiguousTypermediaRoute(tessageType);
   }

   bool HasBindableReceiver(Type tommandType) => GetReceiverCandidates(tommandType).SoleCandidateId != null;

   ReceiverCandidates GetReceiverCandidates(Type tommandType) => ReceiverCandidates.Get(_router, _peerRegistry, tommandType);

   bool HasUnambiguousTypermediaRoute(Type tessageType)
   {
      var liveRouteCount = _router.GetTypermediaRoutes(tessageType).Count;
      return tessageType.Is<IEndpointAddressedTypermediaTessage>() ? liveRouteCount > 0 : liveRouteCount == 1;
   }

   string DescribeHandlerUnavailability(Type tessageType)
   {
      if(GetConnectedHandlerIds(tessageType) is { Count: > 1 } connectedHandlerIds)
         return $"{tessageType.GetFullNameCompilable()} (more than one connected endpoint handles it: {string.Join(", ", connectedHandlerIds)})";

      var knownHandlerIds = _peerRegistry.GetHandlerIds(tessageType);
      return knownHandlerIds.Count == 0
                ? $"{tessageType.GetFullNameCompilable()} (no endpoint that this endpoint has discovered handles it)"
                : $"{tessageType.GetFullNameCompilable()} (none of the known peers that handle it is connected: {string.Join(", ", knownHandlerIds)})";
   }

   IReadOnlyList<EndpointId> GetConnectedHandlerIds(Type tessageType) =>
      tessageType.Is<IAtLeastOnceTommand>()
         ? _router.GetConnectedTommandHandlerIds(tessageType)
         : [.._router.GetTypermediaRoutes(tessageType).Select(route => route.HandlerEndpointId)];
}
