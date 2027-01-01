using Compze.DependencyInjection;
using Compze.Tessaging.Administration._private.Tevents;
using Compze.Internals.Contracts;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging.Engine._private;
using Compze.Tessaging.TessageBus._private.BestEffortDelivery;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.Endpoints;

public abstract partial class Endpoint
{
   sealed class EngineLifecycleAdapter : IEndpointLifecycle
   {
      static readonly TimeSpan SlowTueryThreshold = TimeSpan.FromSeconds(1);

      readonly Endpoint _endpoint;
      readonly IReadOnlyList<Type> _dynamicObserverSubscriptionTypes;

      internal EngineLifecycleAdapter(Endpoint endpoint)
      {
         _endpoint = endpoint;
         _dynamicObserverSubscriptionTypes = endpoint.ServiceLocator.Resolve<TessageHandlerMap>().DynamicObserverSubscriptionTypes;
      }

      public string StopTargetDescription => $"Endpoint '{_endpoint._configuration.Name}' ({_endpoint.Id})";

      public string FatalStopSummary => "It retracted its address, and stopped sending, listening and handling tessages. Any tessages that remain in its inbox are handled when it is started again.";

      public void OnStopRequested()
      {
         _endpoint._requestHandlers.CloseRemoteAdmission();
         //review: This waits for the router's monitor on the thread that calls the stop, before the stop begins to count its time. So a wait
         //   here is neither limited by the stop's timeout nor listed among its phases. The reconciliation pass holds the monitor while it
         //   starts the send loops of a connection: about a second at most on a single processor kept busy (measured 2026-12-24).
         _endpoint._router.OnStopRequested();
      }

      public void OnFinalJoinTimeout()
      {
         _endpoint._requestHandlers.CloseLoopbackAdmission();
         _endpoint._router.CloseTypermediaRoutes();
      }

      public string DescribeExecutingRequests() => _endpoint._requestHandlers.DescribeExecutingRequests();

      public string DescribeRetainedResources(IReadOnlyList<Exception> fatalFailures) => _endpoint.DescribeProcessLock(fatalFailures);

      public void AssertDynamicObserverSubscriptionCovered(TeventObserverRegistration observer) =>
         State.Assert(_dynamicObserverSubscriptionTypes.Any(observer.IsSubscriptionCoveredBy),
                      $"This endpoint does not subscribe to {observer.SubscribedTeventType.FullName} for dynamic observers, so a dynamic observer of that type is rejected. An endpoint advertises its subscriptions to its peers only when it starts, so the observer would silently miss all tevents of the type that other endpoints publish. This applies even if only this endpoint publishes the type, because the endpoint cannot determine that. Subscribe to the type, or to a tevent type that it is compatible with, when you build the endpoint: endpoint.{nameof(EndpointBuilder.SubscribeForDynamicObservers)}<{observer.SubscribedTeventType.Name}>().");

      public async Task RunStopPhasesAsync(LocalTessagingEngine.StopOperation stop, Func<Action<IReadOnlyList<string>>, Task> runEngineStopPhasesAsync)
      {
         using var slowTueryHandoverEnd = new CancellationTokenSource();
         var slowTueryHandover = HandOverSlowTueriesAsync(slowTueryHandoverEnd.Token);
         try { await StopEndpointAsync(stop, runEngineStopPhasesAsync).caf(); }
         finally
         {
            await slowTueryHandoverEnd.CancelAsync().caf();
            await stop.RunPhaseAsync("ending the handover of slow tueries", () => slowTueryHandover).caf();
         }
      }

      ///<summary>If the endpoint expects a successor, cancels the tueries of other endpoints and clients that are still running<br/>
      /// <see cref="SlowTueryThreshold"/> after the stop began. Their callers then send them to the successor. So a slow tuery<br/>
      /// doesn't delay the handover.</summary>
      async Task HandOverSlowTueriesAsync(CancellationToken end)
      {
         await Task.WhenAll(Task.Delay(SlowTueryThreshold, _endpoint._requestHandlers.Clock, end),
                            _endpoint._addressAnnouncement.SuccessorExpected.WaitAsync(end)).caf(ConfigureAwaitOptions.SuppressThrowing);
         if(!end.IsCancellationRequested) await _endpoint._requestHandlers.CancelRemoteTueriesForHandoverAsync().caf();
      }

      async Task StopEndpointAsync(LocalTessagingEngine.StopOperation stop, Func<Action<IReadOnlyList<string>>, Task> runEngineStopPhasesAsync)
      {
         var endpoint = _endpoint;
         stop.ReportPhase("registering cancellation for admitted calls and inbox handlers");
         var handlers = endpoint._requestHandlers;
         Task callCancellation = Task.CompletedTask;
         var callCancellationRegistration = stop.ForcedStopToken.Register(() => callCancellation = handlers.CancelAdmittedCallsAsync());
         var inboxStopRegistration = endpoint.RegisterInboxStopOnCancellation(stop.ForcedStopToken);
         await stop.RunPhaseAsync("interrupting startup", endpoint._startupCancellation.CancelAsync).caf();
         //A start that is still running owns every resource it has acquired. The stop must not touch them until that start has
         //released the lifecycle gate, even if the stop attempt times out first.
         stop.ReportPhase("waiting for startup");
         await endpoint._lifecycleGate.WaitAsync().caf();
         endpoint._lifecycleGate.Release();
         await stop.RunPhaseAsync("stopping its polling for handover requests, and waiting for the work that it runs on such a request to end", () => endpoint.StopHandoverMonitoringAsync(stop)).caf();
         await stop.RunPhaseAsync("retracting its address", () => endpoint.RetractAddressAsync(stop.ReportPhase)).caf();
         //Only a failure in the phases below can mean that a writer is still running. A failure to retract the address is
         //reported, but says nothing about the writers.
         var failureCountBeforeStoppingWriters = stop.FailureCount;
         try
         {
            await stop.RunPhaseAsync("dropping the best-effort tevents waiting for a publisher's handover", () =>
            {
               endpoint.ServiceLocator.Resolve<DeliveringPublisherInstances>().Stop();
               return Task.CompletedTask;
            }).caf();
            await stop.RunPhaseAsync("stopping subscription notification handlers", () => endpoint.ServiceLocator.Resolve<SubscriptionNotificationHandlers>().StopAsync()).caf();
            await stop.RunPhaseAsync("draining admitted remote executions", handlers.AwaitRemoteExecutionsAsync).caf();
            await stop.RunPhaseAsync("stopping outgoing delivery streams", () => endpoint.StopSendingAsync(stop.ReportPhase)).caf();
            await stop.RunPhaseAsync("stopping its outbox", endpoint.StopOutboxAsync).caf();
            await stop.RunPhaseAsync("stopping its transport, and waiting for its callers to close their connections", endpoint.StopListeningAsync).caf();
            await stop.RunPhaseAsync("draining its inbox", () => endpoint.DrainInboxAsync(stop.ForcedStopToken)).caf();
            //This phase comes after the inbox has drained, because the inbox publishes these tevents. It comes before the
            //engine's tevent observation stops, because an observer of administration tevents may publish application tevents.
            //Administration tevents that are published after this phase, by a handling attempt that outlived the draining of the
            //inbox, are dropped.
            await stop.RunPhaseAsync("draining administration tevents", () => endpoint.ServiceLocator.Resolve<AdministrationTeventDispatcher>().StopAsync()).caf();
            await runEngineStopPhasesAsync(unitsOfWork => stop.ReportPhase(DescribePendingUnitsOfWork(unitsOfWork))).caf();
         }
         finally
         {
            await stop.RunPhaseAsync("draining admitted loopback executions", handlers.CloseLoopbackAndDrainAsync).caf();
            //The typermedia routes are closed only now, because the work that has ended above, the loopback executions last,
            //could still call other endpoints.
            endpoint._router.CloseTypermediaRoutes();
            stop.ReportPhase("unregistering cancellation for admitted calls");
            await callCancellationRegistration.DisposeAsync().caf();
            stop.ReportPhase("unregistering cancellation for inbox handlers");
            await inboxStopRegistration.DisposeAsync().caf();
            await stop.RunPhaseAsync("joining cancellation callbacks", () => callCancellation).caf();
         }
         await stop.RunPhaseAsync("waiting until the tessages that it sent to itself have been stored or rolled back, and preparing to release its process lock, if it has one", () => endpoint.FinishProcessOwnershipAsync(stop.FailureCount == failureCountBeforeStoppingWriters, stop.ReportPhase)).caf();
      }

      public Task HandOverAsync(Action<string> reportStopPhase) => _endpoint.HandOverAsync(reportStopPhase);

      static string DescribePendingUnitsOfWork(IReadOnlyList<string> unitsOfWork) =>
         $"waiting for units of work that have published or sent through it to end: {string.Join("; ", unitsOfWork)}. "
       + $"These can be units of work that the application runs itself, such as through {nameof(Typermedia.IIndependentLocalTypermediaNavigator)}. "
       + "Stop that work, or wait for it to end, before you stop the endpoint";
   }
}
