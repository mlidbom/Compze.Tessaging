using System.Collections.Concurrent;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Threading.Tasks;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._private.EndpointCatalog;
using Compze.Tessaging._internal.SystemBX.TransactionsBX;
using Compze.Tessaging.Engine._private;
using Compze.Tessaging.TessageBus._private.RemovedTypes;
using Compze.Tessaging.TessageBus._private.Inbox;
using Compze.Tessaging.TessageBus._private.Outbox;
using Compze.Tessaging.Typermedia;

namespace Compze.Tessaging.Endpoints.ExactlyOnce;

///<summary>
/// The exactly-once endpoint: the <see cref="Endpoint"/> whose TessageBus rung is exactly-once. Everything the best-effort
/// endpoint has, plus the durable vertical in the domain database it joins: the inbox (receiver dedup, transactional retry), the outbox
/// (durable rows, recovery backlog, per-peer exactly-once in-order delivery streams), durably stored known peers, and the
/// tommand senders (<see cref="IUnitOfWorkTommandSender"/> /
/// <see cref="IIndependentTommandSender"/>). Serves all four tessage kinds
/// unconditionally.
///
/// Built from an <see cref="ExactlyOnceEndpointDeclaration{TIdentity}"/>
/// (<see cref="IExactlyOnceEndpointDeclaration.Build"/>). Which machinery carries a given tessage is decided by the tessage's type and the
/// consistency law: a send whose handler is in the handler map executes inline, in the sender's execution — exactly-once by
/// construction, no delivery machinery involved — unless the handler is deferred, when the endpoint's own inbox handles it
/// once the sender has committed, and a send whose handler lives elsewhere crosses the boundary through the durable vertical.
///</summary>
public class ExactlyOnceEndpoint : Endpoint
{
   readonly IInbox _inbox;
   readonly IOutbox _outbox;
   readonly RemovedTypesGuard _removedTypesGuard;
   readonly EndpointProcessLock _processLock;
   readonly IReadOnlyList<Func<IRootResolver, CancellationToken, Task>> _claimCallbacks;
   readonly IReadOnlyList<Func<IRootResolver, CancellationToken, Task>> _handoverRequestCallbacks;
   CancellationTokenSource? _handoverMonitoringCancellation;
   Task _handoverMonitor = Task.CompletedTask;

   CancellationTokenSource? _handoverCallbackCancellation;

   Exception? _handoverCallbackFailure;

   bool _areWritersStopped;

   internal ExactlyOnceEndpoint(IDependencyInjectionContainer container,
                                EndpointConfiguration configuration,
                                IReadOnlyList<IEndpointAddressAnnouncer> addressAnnouncers,
                                IEndpointRegistry? endpointRegistry,
                                IReadOnlyList<Func<IRootResolver, CancellationToken, Task>> claimCallbacks,
                                IReadOnlyList<Func<IRootResolver, CancellationToken, Task>> handoverRequestCallbacks)
      : base(container, configuration, addressAnnouncers, endpointRegistry)
   {
      _inbox = ServiceLocator.Resolve<IInbox>();
      _outbox = ServiceLocator.Resolve<IOutbox>();
      _removedTypesGuard = ServiceLocator.Resolve<RemovedTypesGuard>();
      _processLock = ServiceLocator.Resolve<EndpointProcessLock>();
      _claimCallbacks = claimCallbacks;
      _handoverRequestCallbacks = handoverRequestCallbacks;
   }

   private protected override string DescribeProcessLock(IReadOnlyList<Exception> reportedFailures) => _processLock.DescribeHold(reportedFailures);

   private protected override async Task ClaimProcessLockAsync(CancellationToken cancellationToken)
   {
      await _processLock.AcquireAsync(cancellationToken).caf();
      if(_processLock.IsProcessHandoverEnabled) StartHandoverMonitoring();
   }

   void StartHandoverMonitoring()
   {
      _handoverMonitoringCancellation = new CancellationTokenSource();
      _handoverCallbackCancellation = new CancellationTokenSource();
      var monitoringCancellation = _handoverMonitoringCancellation.Token;
      //Never cancelled before it runs, which would fault the stop's join of it: it ends by its own token.
      _handoverMonitor = Task.RunOutsideTransactionScopeAsync(() => HandOverOnRequestAsync(monitoringCancellation));
   }

   async Task HandOverOnRequestAsync(CancellationToken monitoringCancellation)
   {
      string requester;
      try
      {
         requester = await _processLock.AwaitHandoverRequestAsync(monitoringCancellation).caf();
      }
      catch(OperationCanceledException) when(monitoringCancellation.IsCancellationRequested)
      {
         return;
      }

      this.Log().Info($"Endpoint '{Name}' ({Id}) handing itself over to the process that requests it: {requester}");
      ExpectSuccessor(_processLock.HandoverTimeout);
      if(TryHandOverDuringStartup()) return;
      try
      {
         _handoverCallbackFailure = await RunHandoverRequestCallbacksAsync(monitoringCancellation).caf();
      }
      finally
      {
         StartHandoverStop();
      }
   }

   async Task<Exception?> RunHandoverRequestCallbacksAsync(CancellationToken monitoringCancellation)
   {
      if(_handoverRequestCallbacks.Count == 0) return null;
      var callbackCancellation = _handoverCallbackCancellation._assert().NotNull();
      //Handover callbacks and polling run concurrently. Collect failures from both.
      ConcurrentQueue<Exception> failures = [];
      using var pollCancellation = CancellationTokenSource.CreateLinkedTokenSource(monitoringCancellation);
      await Task.WhenAll(RunCallbacksAndStopPollingAsync(),
                         CollectFailureAsync(() => CancelCallbacksOnRequestEndAsync(callbackCancellation, pollCancellation.Token))).caf();

      return failures.IsEmpty ? null : new AggregateException(
         $"Endpoint '{Name}' ({Id}) was requested to hand itself over to another process, and the work its declaration gives it to run when requested to, with "
       + $"{nameof(ExactlyOnceEndpointBuilder)}.{nameof(ExactlyOnceEndpointBuilder.OnHandoverRequested)}, failed. The endpoint handed itself over all the same, "
       + "so work of the application's that still ran through it may have been rejected, or found the endpoint's container disposed.", failures);

      async Task RunCallbacksAndStopPollingAsync()
      {
         foreach(var work in _handoverRequestCallbacks) await CollectFailureAsync(() => work(ServiceLocator, callbackCancellation.Token)).caf();
         await CollectFailureAsync(pollCancellation.CancelAsync).caf();
      }

      async Task CollectFailureAsync(Func<Task> step)
      {
         try
         {
            await step().caf();
         }
#pragma warning disable CA1031 // Collect callback failures for IEndpoint.Stopped and continue the handover.
         catch(Exception failure)
#pragma warning restore CA1031
         {
            failures.Enqueue(failure);
         }
      }
   }

   async Task CancelCallbacksOnRequestEndAsync(CancellationTokenSource callbackCancellation, CancellationToken pollCancellation)
   {
      try
      {
         await _processLock.AwaitHandoverRequestEndAsync(pollCancellation).caf();
      }
      catch(OperationCanceledException) when(pollCancellation.IsCancellationRequested)
      {
         return;
      }

      this.Log().Warning($"Endpoint '{Name}' ({Id}) cancels the work it runs when requested to hand over: no process requests it any more, as when the process that requested it gave up waiting. "
                       + "Once the work has ended, the endpoint stops all the same, as it does once requested to, and the next process that claims it finds it free.");
      await callbackCancellation.CancelAsync().caf();
   }

   private protected override async Task StopHandoverMonitoringAsync(LocalTessagingEngine.StopOperation stop)
   {
      if(_handoverMonitoringCancellation is not {} monitoringCancellation) return;
      var callbackCancellation = _handoverCallbackCancellation._assert().NotNull();
      await monitoringCancellation.CancelAsync().caf();
      var forcedStopRegistration = stop.ForcedStopToken.Register(callbackCancellation.Cancel);
      //refactor: A handover callback that awaits IEndpoint.StopAsync or endpoint disposal waits for a stop
      //   that is itself waiting for the callback. Only the stop timeout breaks the deadlock, after the 30-second
      //   grace period and five-second final join. ExactlyOnceEndpointBuilder.OnHandoverRequested documents
      //   this restriction. An async-local guard would also affect work started and left running by the callback.
      await _handoverMonitor.caf(ConfigureAwaitOptions.SuppressThrowing);
      await forcedStopRegistration.DisposeAsync().caf();
      if(_handoverCallbackFailure is {} failure) stop.RecordFailureWithoutForcingStop(failure);
      await _handoverMonitor.caf();
      monitoringCancellation.Dispose();
      callbackCancellation.Dispose();
   }

   private protected override async Task RunClaimCallbacksAsync(CancellationToken cancellationToken)
   {
      foreach(var work in _claimCallbacks) await work(ServiceLocator, cancellationToken).caf();
   }

   private protected override async Task FinishProcessOwnershipAsync(bool areWritersStopped, Action<string> reportStopPhase)
   {
      reportStopPhase("joining the admissions of the tessages it sent itself");
      await _inbox.CloseSelfSendAdmissionAsync(unitsOfWork => reportStopPhase(DescribePendingApplicationUnitsOfWork(unitsOfWork))).caf();
      if(!areWritersStopped) return;

      reportStopPhase("closing its tommand runner");
      await _inbox.CloseTommandRunnerAfterWorkEndedAsync().caf();
      _areWritersStopped = true;
   }

   private protected override async Task HandOverAsync(Action<string> reportStopPhase)
   {
      if(!_areWritersStopped) return;
      reportStopPhase("disposing its container, to hand the endpoint over");
      await DisposeContainerOnceAsync(reportStopPhase).caf();
   }

   private protected override async Task ReleaseProcessLockAsync(Action<string> reportStep)
   {
      if(!_areWritersStopped) return;
      reportStep("releasing its process lock");
      await _processLock.ReleaseAsync().caf();
   }

   static string DescribePendingApplicationUnitsOfWork(IReadOnlyList<string> unitsOfWork) =>
      $"waiting for units of work that the application runs itself to end: {string.Join("; ", unitsOfWork)}. The endpoint's stop cancels and joins "
    + $"the units of work the endpoint runs, but not those the application runs itself, such as through {nameof(IIndependentLocalTypermediaNavigator)} "
    + $"or {nameof(IIndependentTommandSender)}: of those it waits for each that sent the endpoint a tessage, since it holds its process lock until "
    + "that tessage's row is written or rolled back. Stop that work, or wait for it to end, before stopping the endpoint";

   private protected override async Task OpenInboxAndStartOutboxAsync(CancellationToken cancellationToken)
   {
      await _inbox.OpenAsync(cancellationToken).caf();
      var unhandledTessages = await _inbox.GetUnhandledTessagesAsync(cancellationToken).caf();
      await _removedTypesGuard.AssertNoPendingTessagesOfRemovedTypesAsync(unhandledTessages, cancellationToken).caf();
      _inbox.Recover(unhandledTessages);
      await _outbox.StartAsync().caf();
   }

   private protected override void StartHandling() => _inbox.StartHandling();

   private protected override Task StopOutboxAsync() => _outbox.StopAsync();

   private protected override async Task DrainInboxAsync(CancellationToken cancellationToken) => await _inbox.DrainAndStopHandlingAsync(cancellationToken).caf();

   private protected override CancellationTokenRegistration RegisterInboxStopOnCancellation(CancellationToken cancellationToken) => _inbox.RegisterHandlingStopOnCancellation(cancellationToken);
}
