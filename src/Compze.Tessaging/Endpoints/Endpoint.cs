using System.Transactions;
using Compze.Internals.UnitOfWork;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.Discovery._private;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Internals.TransactionsBX;
using Compze.Threading;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging.Engine._private;
using Compze.Tessaging._private.EndpointCatalog;
using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging.Peers._internal;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._internal.SystemBX.TransactionsBX;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging._private.Transport;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Endpoints;

///<summary>
/// An endpoint: a LocalTessagingEngine given identity and a wire — an <see cref="EndpointId"/> (stable identity across
/// restarts), one transport server with one address, discovery and announcement, the router, its known peers, and the TessageBus
/// delivery machinery of its tier. There are exactly two endpoint types, differing only in what crossing the endpoint
/// boundary guarantees: <see cref="BestEffortEndpoint"/> and <see cref="ExactlyOnceEndpoint"/>. Both serve all four tessage
/// kinds, unconditionally.
///
/// The endpoint is first-class: a plain composition root that owns its container and drives its own lifecycle —
/// <see cref="StartAsync"/> runs the up-phases in order (listen → announce → send), <see cref="StopAsync"/> runs the mirror
/// (retract → stop sending → stop listening → drain), so an announced address is always one that is actually listening,
/// and disposal stops the endpoint unless it already stopped, then disposes its container. A fatal failure in the endpoint's
/// own machinery (<see cref="FatalFailures"/>) stops it at once, without draining, and faults <see cref="Stopped"/>.
/// An <see cref="IEndpointHost"/> is an optional convenience starting and disposing several endpoints together; it adds
/// nothing an endpoint cannot do alone.
///</summary>
public abstract partial class Endpoint : IEndpoint
{
   readonly IDependencyInjectionContainer _container;
   readonly EndpointConfiguration _configuration;
   readonly IEndpointTransportServer _transportServer;
#pragma warning disable CA2213 // The endpoint container owns the map; the stopping attempt needs its gate without resolving during a timeout.
   readonly TransportRequestHandlerMap _requestHandlers;
#pragma warning restore CA2213
   readonly EndpointAddressAnnouncement _addressAnnouncement;
   //Null when the endpoint declares no discovery registry: it serves whatever reaches it, and its own handler map serves its sends inline, but it connects to no other endpoint.
   readonly IEndpointRegistry? _endpointRegistry;
   readonly ITessagingRouter _router;
   readonly IPeerRegistry _peerRegistry;
   readonly IHandlerAvailability _handlerAvailability;
   readonly IBackgroundExceptionReporter _backgroundExceptionReporter;
#pragma warning disable CA2213 // The endpoint's container created its engine, and disposes it with the other components it created.
   readonly LocalTessagingEngine _engine;
#pragma warning restore CA2213

   //Only one startup mutates the endpoint at once. Stop is requested independently, and joins a startup
   //that already passed its stop check before it runs teardown or releases the process lock.
   readonly CancellationTokenSource _startupCancellation = new();
#pragma warning disable CA2213 // The endpoint never requests AvailableWaitHandle, so the semaphore owns no OS handle. Disposing it would break concurrent and later starts and stops.
   readonly SemaphoreSlim _lifecycleGate = new(1, 1);
#pragma warning restore CA2213
   internal Task StoppingFinished => _engine.StoppingFinished;
   internal bool HasReportedFatalFailureBeforeStopCompletion => _engine.HasReportedFatalFailureBeforeStopCompletion;
   TaskCompletionSource? _disposal;
   readonly TaskCompletionSource _containerDisposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
   int _containerDisposalStarted;

   bool _isListening;
   bool _isSending;
   bool _startCompleted;
   readonly IMonitor _startupCompletionLock = IMonitor.New();

   private protected Endpoint(IDependencyInjectionContainer container,
                              EndpointConfiguration configuration,
                              IReadOnlyList<IEndpointAddressAnnouncer> addressAnnouncers,
                              IEndpointRegistry? endpointRegistry)
   {
      _container = container;
      _configuration = configuration;
      _addressAnnouncement = new EndpointAddressAnnouncement(configuration.Id, addressAnnouncers);
      _endpointRegistry = endpointRegistry;
      ServiceLocator = container.RootResolver;
      _requestHandlers = ServiceLocator.Resolve<TransportRequestHandlerMap>();
      _transportServer = ServiceLocator.Resolve<IEndpointTransportServer>();
      _router = ServiceLocator.Resolve<ITessagingRouter>();
      _peerRegistry = ServiceLocator.Resolve<IPeerRegistry>();
      _handlerAvailability = ServiceLocator.Resolve<IHandlerAvailability>();
      _backgroundExceptionReporter = ServiceLocator.Resolve<IBackgroundExceptionReporter>();
      _engine = ServiceLocator.Resolve<LocalTessagingEngine>();
      _engine.AttachEndpointLifecycle(new EngineLifecycleAdapter(this));
   }

   internal EndpointId Id => _configuration.Id;

   internal string Name => _configuration.Name;

   public IRootResolver ServiceLocator { get; }

   ///<summary>The address where the endpoint's one transport server listens — serving every remotable capability the endpoint<br/>
   /// speaks, of every tessage kind. Null until the endpoint is listening, and again once it stops: the transport server clears<br/>
   /// its address before tearing down, so this is safe to read concurrently with the endpoint starting or stopping.</summary>
   public EndpointAddress? Address => _transportServer.Address;

   public bool IsRunning => _isListening && _isSending;

   public Task Stopped
   {
      get
      {
         //review-naming: IEndpoint.Stopped, for the task that completes when the endpoint stops and faults on a fatal failure.
         //   Completion, as in TPL Dataflow and channels, is the other candidate. (unmappable-advertised-types, 2026-11-28)
         return _engine.Stopped;
      }
   }

   public async Task StartAsync(CancellationToken cancellationToken = default)
   {
      State.Assert(Transaction.Current == null,
                   $"Endpoint '{_configuration.Name}' ({Id}) was started inside a transaction, and starting an endpoint can't take part in one: it claims the endpoint, announces it and begins to handle tessages, none of which a rollback would undo. Nothing has started. Start it outside the transaction.");
      Task? stopping;
      try
      {
         //What the start leaves running outlives any TransactionScope of the caller's, such as one that suppresses the transaction.
         stopping = await Task.RunOutsideTransactionScopeAsync(() => RunStartupUnlessStoppingAsync(cancellationToken)).caf();
      }
      catch(OperationCanceledException cancellation) when(cancellationToken.IsCancellationRequested)
      {
         //A cancelled start leaves no half-started endpoint: it stops the endpoint, as a forced stop does, which releases what
         //the start acquired - the process lock last - before the start reports its cancellation.
         this.Log().Info($"Endpoint '{_configuration.Name}' ({Id}) stopping: its start was cancelled");
         await _engine.StartOrJoinStopAsync(LocalTessagingEngine.StopTrigger.ExplicitStop, cancellationToken).caf();
         throw new OperationCanceledException($"The start of endpoint '{_configuration.Name}' ({Id}) was cancelled, and the endpoint has stopped.", cancellation, cancellationToken);
      }
      catch(OperationCanceledException interruption) when(_engine.HasHandoverStarted)
      {
         throw new EndpointHandoverDuringStartupException(_configuration, interruption);
      }
      catch(OperationCanceledException) when(_engine.HasFatalStopStarted)
      {
         throw new FatalEndpointStartupException(_configuration, await GetFatalStopExceptionAsync().caf());
      }
      catch(Exception failure) when(IsStartupResponsibleForCleanup)
      {
         //A failed start unwinds as a cancelled one does: what it started stops, and the endpoint's disposal releases the rest.
         this.Log().Info($"Endpoint '{_configuration.Name}' ({Id}) stopping: its start failed");
         await StopAfterFailedStartAsync(failure, cancellationToken).caf();
         throw;
      }

      if(stopping == null) return;
      //Surface a fatal or timed-out stop without holding the gate another caller needs to force that stop.
      await stopping.caf();
      State.Assert(false, $"Endpoint '{_configuration.Name}' ({Id}) has stopped, and a stopped endpoint never starts again: build a new endpoint from its declaration instead.");
   }

   bool IsStartupResponsibleForCleanup => _isListening && !_startCompleted && !_engine.HasStopStarted;

   async Task<Exception> GetFatalStopExceptionAsync()
   {
      await Stopped.caf(ConfigureAwaitOptions.SuppressThrowing);
      return Stopped.Exception._assert().NotNull().InnerException._assert().NotNull();
   }

   async Task StopAfterFailedStartAsync(Exception failure, CancellationToken cancellationToken)
   {
      try
      {
         await _engine.StartOrJoinStopAsync(LocalTessagingEngine.StopTrigger.ExplicitStop, cancellationToken).caf();
      }
      catch(Exception stopFailure)
      {
         throw new AggregateException($"The start of endpoint '{_configuration.Name}' ({Id}) failed, and so did the stop that followed it.", failure, stopFailure);
      }
   }

   async Task<Task?> RunStartupUnlessStoppingAsync(CancellationToken cancellationToken)
   {
      await _lifecycleGate.WaitAsync(cancellationToken).caf();
      try
      {
         ThrowIfDisposed();
         if(_engine.CurrentStopAttempt is {} stopping) return stopping;

         using var startupCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _startupCancellation.Token);
         await StartListeningAsync(startupCancellation.Token).caf();
         await AnnounceAddressAsync(startupCancellation.Token).caf();
         await StartSendingAsync(startupCancellation.Token).caf();
         CompleteStartupUnlessHandingOver();
         return null;
      }
      finally { _lifecycleGate.Release(); }
   }

   void CompleteStartupUnlessHandingOver() => _startupCompletionLock.Locked(() =>
   {
      if(_engine.HasHandoverStarted) throw new OperationCanceledException($"The start of endpoint '{_configuration.Name}' ({Id}) was interrupted as it completed: another process requested the endpoint.");
      _startCompleted = true;
   });

   async Task StartListeningAsync(CancellationToken cancellationToken)
   {
      State.Assert(!_isListening);
      //refactor: Every lifecycle step of every endpoint, here and in the other start and stop phases, is logged at Information,
      //   which a console logger shows by default: a process hosting a few endpoints prints a dozen lines at each start and stop.
      //   Debug would suit steps that go as planned. (website-and-docs, 2026-11-24)
      this.Log().Info($"Endpoint '{_configuration.Name}' ({Id}) starting to listen");

      //Whether this process may run the endpoint at all is decided before the endpoint touches anything else: a rejected claim
      //throws out of here with the endpoint still fully un-started, so its teardown has nothing to unwind. However the claim
      //ends, cancelled included, it either holds the lock, which the stop releases, or holds nothing.
      cancellationToken.ThrowIfCancellationRequested();
      await ClaimProcessLockAsync(cancellationToken).caf();
      _isListening = true;

      cancellationToken.ThrowIfCancellationRequested();
      await _peerRegistry.StartAsync(cancellationToken).caf();
      await OpenInboxAndStartOutboxAsync(cancellationToken).caf();
      //Once the endpoint has loaded its known peers and its storage is ready, what the work publishes or sends is delivered as from any
      //unit of work. Before the endpoint handles anything, its handlers find what that work readied, such as a store's first load.
      await RunClaimCallbacksAsync(cancellationToken).caf();
      StartHandling();
      cancellationToken.ThrowIfCancellationRequested();
      await _transportServer.StartAsync().caf();
   }

   Task AnnounceAddressAsync(CancellationToken cancellationToken)
   {
      State.Assert(_isListening);
      cancellationToken.ThrowIfCancellationRequested();
      this.Log().Info($"Endpoint '{_configuration.Name}' ({Id}) announcing address");
      _addressAnnouncement.Announce(_transportServer.Address._assert().NotNull()); //The listening phase already ran, so the server has an address.
      return Task.CompletedTask;
   }

   async Task StartSendingAsync(CancellationToken cancellationToken)
   {
      State.Assert(!_isSending);
      this.Log().Info($"Endpoint '{_configuration.Name}' ({Id}) starting to send");
      _isSending = true;

      //The router converges on the registry's membership - minus the endpoint's own announced address: routes lead only to
      //other endpoints, since the handler map serves the tommands in the handler map inline and the endpoint's own tevent subscriptions by
      //in-boundary participation. The endpoint's own listening phase already ran: the transport server's address exists here,
      //and so does every durable storage the exactly-once tier initialized - which is what lets the connections' exactly-once
      //streams load their recovery backlogs when delivery starts.
      await _router.StartMaintainingConnectionsAsync(_endpointRegistry, _transportServer.Address._assert().NotNull(), _addressAnnouncement, cancellationToken).caf();
      _router.StartDelivery();
   }

   async Task StopSendingAsync(Action<string> reportStopPhase)
   {
      if(!_isSending) return;
      this.Log().Info($"Endpoint '{_configuration.Name}' ({Id}) stopping sending");
      _isSending = false;
      await _router.StopDeliveryAsync(reportStopPhase).caf();
   }

   Task RetractAddressAsync(Action<string> reportStopPhase)
   {
      if(!_addressAnnouncement.IsAnnounced) return Task.CompletedTask;
      this.Log().Info($"Endpoint '{_configuration.Name}' ({Id}) retracting address");
      _addressAnnouncement.Retract(reportStopPhase);
      return Task.CompletedTask;
   }

   internal async Task StopListeningAsync()
   {
      if(!_isListening) return;
      this.Log().Info($"Endpoint '{_configuration.Name}' ({Id}) stopping listening");
      _isListening = false;
      _requestHandlers.CloseRemoteAdmission();
      await _requestHandlers.AwaitRemoteExecutionsAsync().caf();
      _router.Stop();
      await _transportServer.StopAsync().caf();
   }

#pragma warning disable CA1068 // Magnus, topic 70 (2026-12-02): callers pass the optional timeout more rarely than the cancellation token.
   public async Task AwaitReadinessAsync(ReadinessTypes readinessTypes, CancellationToken cancellationToken = default, TimeSpan? timeout = null)
#pragma warning restore CA1068
   {
      ThrowIfDisposed();
      //Asserted rather than waited for: readiness measures the world outside the endpoint, and an endpoint that has not
      //started cannot see that world - its router discovers nothing before the sending phase - so awaiting readiness on it
      //would time out with a message blaming the deployment for what is a startup-ordering mistake here.
      State.Assert(IsRunning, () => "Readiness is awaited on a started endpoint: start the endpoint (or the host that owns it) first.");
      await _handlerAvailability.AwaitHandlersAsync(readinessTypes, timeout, cancellationToken).caf();
   }

   private protected virtual Task ClaimProcessLockAsync(CancellationToken cancellationToken) => Task.CompletedTask;

   private protected virtual Task RunClaimCallbacksAsync(CancellationToken cancellationToken) => Task.CompletedTask;

   private protected virtual void StartHandling() {}

   private protected virtual Task StopHandoverMonitoringAsync(LocalTessagingEngine.StopOperation stop) => Task.CompletedTask;

   private protected virtual Task FinishProcessOwnershipAsync(bool areWritersStopped, Action<string> reportStopPhase) => Task.CompletedTask;

   private protected virtual Task HandOverAsync(Action<string> reportStopPhase) => Task.CompletedTask;

   private protected virtual Task ReleaseProcessLockAsync(Action<string> reportStep) => Task.CompletedTask;

   private protected void StartHandoverStop() => _ = StopForHandoverAsync();

   private protected bool TryHandOverDuringStartup() => _startupCompletionLock.Locked(() =>
   {
      if(_startCompleted) return false;
      StartHandoverStop();
      return true;
   });

   async Task StopForHandoverAsync() =>
      await _engine.StartOrJoinStopAsync(LocalTessagingEngine.StopTrigger.Handover, CancellationToken.None).caf(ConfigureAwaitOptions.SuppressThrowing);

   private protected virtual Task OpenInboxAndStartOutboxAsync(CancellationToken cancellationToken) => Task.CompletedTask;

   private protected virtual Task StopOutboxAsync() => Task.CompletedTask;

   private protected virtual Task DrainInboxAsync(CancellationToken cancellationToken) => Task.CompletedTask;

   private protected virtual CancellationTokenRegistration RegisterInboxStopOnCancellation(CancellationToken cancellationToken) => default;

   public async Task StopAsync(CancellationToken cancellationToken = default)
   {
      _engine.AssertStopAllowed(UnitOfWorkId.Current, $"{nameof(IEndpoint)}.{nameof(IEndpoint.StopAsync)}", $"endpoint '{_configuration.Name}' ({Id})");
      await _engine.StartOrJoinStopAsync(LocalTessagingEngine.StopTrigger.ExplicitStop, cancellationToken).caf();
   }

   public async Task HandOverToSuccessorAsync(TimeSpan successorAnnouncementTimeout, CancellationToken cancellationToken = default)
   {
      Argument.Assert(successorAnnouncementTimeout > TimeSpan.Zero, $"A successor announces the endpoint some time after the retraction, so the time it has is positive: {successorAnnouncementTimeout}.");
      _engine.AssertStopAllowed(UnitOfWorkId.Current, $"{nameof(IEndpoint)}.{nameof(IEndpoint.HandOverToSuccessorAsync)}", $"endpoint '{_configuration.Name}' ({Id})");
      ExpectSuccessor(successorAnnouncementTimeout);
      await _engine.StartOrJoinStopAsync(LocalTessagingEngine.StopTrigger.ExplicitStop, cancellationToken).caf();
   }

   private protected void ExpectSuccessor(TimeSpan successorAnnouncementTimeout) => _addressAnnouncement.ExpectSuccessor(successorAnnouncementTimeout);

   internal bool HasStoppedOnInternalFatalFailure => _engine.HasStoppedOnInternalFatalFailure;

   private protected virtual string DescribeProcessLock(IReadOnlyList<Exception> reportedFailures) => "This endpoint has no process lock.";

   ///<summary>Stops the endpoint and releases its resources. If the stop times out, the call throws and the release runs on<br/>
   /// the thread pool once the stop finishes. A later call awaits that release and throws what it failed on.</summary>
   public ValueTask DisposeAsync() => new(DisposeWithinStopTimeoutAsync(null));

   internal Task? Disposal => Volatile.Read(ref _disposal)?.Task;

   internal async Task DisposeWithinStopTimeoutAsync(Action<Task>? onTimeout)
   {
      if(!StoppingFinished.IsCompleted)
         _engine.AssertStopAllowed(UnitOfWorkId.Current, nameof(IAsyncDisposable.DisposeAsync), $"endpoint '{_configuration.Name}' ({Id})");

      if(Disposal is {} startedDisposal && (onTimeout == null || StoppingFinished.IsCompleted))
      {
         await startedDisposal.caf();
         return;
      }

      this.Log().Info($"Endpoint '{_configuration.Name}' ({Id}) disposing");
      //Completes synchronously when the caller stopped the endpoint first, so the container's disposal below begins on the
      //calling thread - what a caller whose components are bound to one thread stops first for (see IEndpoint.StopAsync).
      var stopping = _engine.StartOrJoinStopAsync(LocalTessagingEngine.StopTrigger.Disposal, CancellationToken.None);
      await stopping.caf(ConfigureAwaitOptions.SuppressThrowing);
      var disposal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      var previous = Interlocked.CompareExchange(ref _disposal, disposal, null);
      if(!StoppingFinished.IsCompleted)
      {
         if(previous == null) _ = ReleaseAfterTimeoutAsync(disposal, stopping);
         onTimeout?.Invoke((previous ?? disposal).Task);
         await stopping.caf();
         return;
      }

      if(previous != null)
      {
         await previous.Task.caf();
         return;
      }

      try { await ReleaseResourcesAsync().caf(); }
      finally { disposal.SetResult(); }
   }

   async Task ReleaseAfterTimeoutAsync(TaskCompletionSource disposal, Task timedOutAttempt)
   {
      var release = Task.Run(() => TransactionScopeBX.SuppressAmbientAsync(async () =>
      {
         await StoppingFinished.caf(ConfigureAwaitOptions.SuppressThrowing);
         await ReleaseResourcesAsync(timedOutAttempt).caf();
      }));
      await release.caf(ConfigureAwaitOptions.SuppressThrowing);
      disposal.SetFromTask(release);
      if(disposal.Task.Exception is {} failure) _backgroundExceptionReporter.ReportException(failure.InnerExceptions.Single());
      if(disposal.Task.IsCanceled) _backgroundExceptionReporter.ReportException(new TaskCanceledException(disposal.Task));
   }

   async Task ReleaseResourcesAsync(Task? timedOutAttempt = null)
   {
      var containerDisposal = DisposeContainerOnceAsync(reportStep: static _ => {});
      await containerDisposal.caf(ConfigureAwaitOptions.SuppressThrowing);
      await _engine.StopOnFatalFailureTask.caf();
      ThrowDisposalFailures(containerDisposal, timedOutAttempt);
   }

   private protected async Task DisposeContainerOnceAsync(Action<string> reportStep)
   {
      if(Interlocked.Exchange(ref _containerDisposalStarted, 1) != 0)
      {
         await _containerDisposed.Task.caf();
         return;
      }

      try
      {
         //The container disposes the transport server with the other components it created. The stopping phases have stopped
         //the server, so disposing it touches none of those, such as the request handler map the server served.
         await FailureGatherer.RunEachAsync($"Endpoint '{_configuration.Name}' ({Id}) failed both to dispose its container and to release its process lock.",
                                            () => _container.DisposeAsync().AsTask(),
                                            () => ReleaseProcessLockAsync(reportStep)).caf();
      }
      finally
      {
         _startupCancellation.Dispose();
         _containerDisposed.TrySetResult();
      }
   }

   internal bool IsWaitingAfterStopTimeout => _engine.IsWaitingAfterStopTimeout;

   void ThrowIfDisposed()
   {
      if(Disposal != null)
         throw new ObjectDisposedException(_configuration.Name, $"Endpoint '{_configuration.Name}' ({Id}) has been disposed.");
   }

   void ThrowDisposalFailures(Task containerDisposal, Task? timedOutAttempt)
   {
      var failures = new FailureGatherer();
      failures.Add(_engine.GetUnreportedStopFailures(timedOutAttempt));
      failures.Add(GetFailures(containerDisposal));
      if(FindUnreportedFailures() is {} unreportedFailures) failures.Add(unreportedFailures);
      failures.ThrowIfAny($"Endpoint '{_configuration.Name}' ({Id}) was disposed with several failures. Of what its stop failed on that no other call reported, the failure releasing its resources and the failures on background threads, these are the ones that occurred, in that order.");

      static IEnumerable<Exception> GetFailures(Task task) => task.IsCanceled ? [new TaskCanceledException(task)] : task.Exception?.InnerExceptions ?? [];
   }

   AggregateException? FindUnreportedFailures()
   {
      var failures = _engine.UnreportedFatalFailures
                            .Concat(_backgroundExceptionReporter.ReportedExceptions)
                            .ToList();
      return failures.Count > 0 ? new AggregateException("Exceptions were thrown on background threads during endpoint execution.", failures) : null;
   }
}
