using Compze.Tessaging._private.Routing;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Typermedia;
using Compze.Threading;
using Compze.Threading.Tasks;

namespace Compze.Tessaging._private.HandlerAvailability;

///<summary>Tracks the live routes one typermedia tessage could travel, for the duration of its call. Each router update<br/>
/// evaluates <see cref="IsSettled"/> again, until one route is found, the stop of the endpoint or client is requested, or the<br/>
/// handler-availability timeout expires.</summary>
///<remarks>The last evaluation determines which exception to report: a new lookup could see a handler that connected<br/>
/// after the timeout. The router rechecks the condition on route and advertisement changes.</remarks>
abstract class TypermediaRouteWait : ITypermediaRouteWait
{
   readonly HandlerAvailabilityTimeout _timeout;
   readonly TimeProvider _clock;
   readonly HandlerWaitEndReason _stopReason;

   ///<summary>Null until the timeout counts, which it doesn't while the first discovery runs.</summary>
   HandlerAvailabilityTimeout.Countdown? _countdown;
   bool _isStopping;
   bool _hasLookedForRoutes;
   ///<summary>What the call failed with when it was last sent: to an endpoint that was stopping or couldn't be reached, or over a connection<br/>
   /// that was lost. Null until it has been sent in vain.</summary>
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
   protected IReadOnlyList<TypermediaRoute> LiveRoutes { get; private set; } = [];

   ///<summary>The endpoints discovered so far whose last-known advertisement serves the tessage's type.</summary>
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

   ///<summary>Whether the handler-availability timeout is to count from now on, or needn't, since the wait has ended.</summary>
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

   public void ResumeAfterLostConnection(PeerExchangeFailedException lostConnection)
   {
      _countdown!.Resume();
      RecordFailure(lostConnection);
   }

   ///<summary>Records that the call was sent in vain over the route it had, and failed with <paramref name="failure"/>.</summary>
   void RecordFailure(PeerExchangeFailedException failure)
   {
      _lastFailure = failure;
      LiveRoutes = [];
   }

   ///<summary>Whether the wait has ended: the one route is found, or the endpoint or client is stopping, and so waits for no other endpoint to<br/>
   /// connect.</summary>
   bool IsSettled()
   {
      _isStopping = Router.IsStopRequested;
      //A call that has waited, or was sent in vain, looks no more once its endpoint is stopping: by the time it is woken, the stop may
      //have ended, and the router then rejects every look-up.
      if(!_isStopping || !_hasLookedForRoutes) LookForRoutes();
      return LiveRoutes.Count == 1 || _isStopping;
   }

   protected virtual void LookForRoutes()
   {
      _hasLookedForRoutes = true;
      LiveRoutes = SelectUsableRoutes(Router.GetTypermediaRoutes(TessageType));
   }

   ///<summary>Returns the one route, once the wait has ended, or throws an exception that says why there is none.</summary>
   TypermediaRoute GetRouteOrThrow()
   {
      if(LiveRoutes.Count == 1) return LiveRoutes[0];
      throw CreateException(_isStopping ? _stopReason : HandlerWaitEndReason.FromTimeout(_timeout.Duration));
   }

   protected abstract IReadOnlyList<TypermediaRoute> SelectUsableRoutes(IReadOnlyList<TypermediaRoute> liveRoutes);

   protected abstract Exception CreateException(HandlerWaitEndReason waitEndReason);

   ///<summary>For when <paramref name="handlers"/>, which were discovered handling the type, aren't available.</summary>
   private protected HandlerUnavailableException CreateHandlerUnavailableException(IReadOnlyList<EndpointId> handlers, HandlerWaitEndReason waitEndReason) =>
      HandlerUnavailableException.Create(TessageType, handlers, waitEndReason,
                                         reason: handlers.Select(Router.FindReasonForNoCalls).FirstOrDefault(it => it != null) ?? _lastFailure?.Cause,
                                         Router.FailedConnections, Router.RegistryFailure);
}
