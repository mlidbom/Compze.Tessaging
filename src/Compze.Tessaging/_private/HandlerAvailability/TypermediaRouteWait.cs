using Compze.Tessaging._private.Routing;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Typermedia;
using Compze.Threading;
using Compze.Threading.Tasks;

namespace Compze.Tessaging._private.HandlerAvailability;

abstract class TypermediaRouteWait : ITypermediaRouteWait
{
   readonly HandlerAvailabilityTimeout _timeout;
   readonly TimeProvider _clock;
   readonly HandlerWaitEndReason _stopReason;

   HandlerAvailabilityTimeout.Countdown? _countdown;
   bool _isStopping;
   bool _hasReadLiveRoutes;
   PeerExchangeFailedException? _lastFailure;

   private protected TypermediaRouteWait(Type tessageType, ITypermediaRouter router, HandlerAvailabilityTimeout timeout, TimeProvider clock, HandlerWaitEndReason stopReason)
   {
      TessageType = tessageType;
      Router = router;
      _timeout = timeout;
      _clock = clock;
      _stopReason = stopReason;
   }

   protected Type TessageType { get; }
   protected ITypermediaRouter Router { get; }
   protected IReadOnlyList<TypermediaRoute> UsableRoutes { get; private set; } = [];

   protected IReadOnlyList<EndpointId> KnownHandlerIds => Router.GetKnownHandlerIds(TessageType);

   public async Task<TypermediaRoute> AwaitRouteAsync(CancellationToken cancellationToken)
   {
      if(!Router.HasConnectedToRegisteredEndpoints) await Router.TryAwaitRoutingConditionAsync(IsSettledOrDiscovered, WaitTimeout.Infinite, cancellationToken).caf();
      _countdown ??= _timeout.StartCountdown(_clock);
      await Router.TryAwaitRoutingConditionAsync(IsSettled, _countdown.Remaining, cancellationToken).caf();
      _countdown.Pause();
      return GetRouteOrThrow();
   }

   public TypermediaRoute AwaitRoute(CancellationToken cancellationToken)
   {
      if(!Router.HasConnectedToRegisteredEndpoints) Router.TryAwaitRoutingCondition(IsSettledOrDiscovered, WaitTimeout.Infinite, cancellationToken);
      _countdown ??= _timeout.StartCountdown(_clock);
      Router.TryAwaitRoutingCondition(IsSettled, _countdown.Remaining, cancellationToken);
      _countdown.Pause();
      return GetRouteOrThrow();
   }

   bool IsSettledOrDiscovered() => IsSettled() || Router.HasConnectedToRegisteredEndpoints;

   public void CloseRoute(TypermediaRoute route, PeerExchangeFailedException rejection)
   {
      _countdown!.Resume();
      RecordFailure(rejection);
      Router.CloseTypermediaRoute(route, rejection);
   }

   public void SuspendRoute(TypermediaRoute route, PeerExchangeFailedException failure)
   {
      _countdown!.CancelPause();
      RecordFailure(failure);
      Router.SuspendTypermediaRoute(route, failure);
   }

   public void ResumeAfterLostConnection(PeerExchangeFailedException connectionLoss)
   {
      _countdown!.Resume();
      RecordFailure(connectionLoss);
   }

   void RecordFailure(PeerExchangeFailedException failure)
   {
      _lastFailure = failure;
      UsableRoutes = [];
   }

   bool IsSettled()
   {
      _isStopping = Router.IsStopRequested;
      //Once the endpoint is stopping, a call that has already waited, or that was sent without success, doesn't look for a route
      //again. By the time the call wakes, the stop may have ended, and the router then rejects every lookup.
      if(!_isStopping || !_hasReadLiveRoutes) ReadLiveRoutes();
      return UsableRoutes.Count == 1 || _isStopping;
   }

   protected virtual void ReadLiveRoutes()
   {
      _hasReadLiveRoutes = true;
      UsableRoutes = SelectUsableRoutes(Router.GetTypermediaRoutes(TessageType));
   }

   TypermediaRoute GetRouteOrThrow()
   {
      if(UsableRoutes.Count == 1) return UsableRoutes[0];
      throw CreateException(_isStopping ? _stopReason : HandlerWaitEndReason.FromTimeout(_timeout.Duration));
   }

   protected abstract IReadOnlyList<TypermediaRoute> SelectUsableRoutes(IReadOnlyList<TypermediaRoute> liveRoutes);

   protected abstract Exception CreateException(HandlerWaitEndReason waitEndReason);

   private protected HandlerUnavailableException CreateHandlerUnavailableException(IReadOnlyList<EndpointId> handlers, HandlerWaitEndReason waitEndReason) =>
      HandlerUnavailableException.Create(TessageType, handlers, waitEndReason,
                                         reason: handlers.Select(Router.FindCallBlockingFailure).FirstOrDefault(it => it != null) ?? _lastFailure?.Cause,
                                         Router.FailedConnections, Router.RegistryFailure);
}
