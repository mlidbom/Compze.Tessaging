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

///<summary>The base class of the two kinds of endpoint, <see cref="BestEffortEndpoint"/> and<br/>
/// <see cref="ExactlyOnceEndpoint"/>. See <see cref="IEndpoint"/>.</summary>
public abstract partial class Endpoint : IEndpoint
{
   readonly IDependencyInjectionContainer _container;
   readonly EndpointConfiguration _configuration;
   readonly IEndpointTransportServer _transportServer;
#pragma warning disable CA2213 // The endpoint's container owns the map. A stop that has timed out needs the map's gate, and must not resolve the map from the container then, so it uses this reference.
   readonly TransportRequestHandlerMap _requestHandlers;
#pragma warning restore CA2213
   readonly EndpointAddressAnnouncement _addressAnnouncement;
   //Null when the endpoint declares no discovery registry. Such an endpoint handles the requests that reach it, and handles
   //inline what it sends to its own handlers, but it connects to no other endpoint.
   readonly IEndpointRegistry? _endpointRegistry;
   readonly ITessagingRouter _router;
   readonly IPeerRegistry _peerRegistry;
   readonly IHandlerAvailability _handlerAvailability;
   readonly IBackgroundExceptionReporter _backgroundExceptionReporter;
#pragma warning disable CA2213 // The endpoint's container created its engine, and disposes it with the other components it created.
   readonly LocalTessagingEngine _engine;
#pragma warning restore CA2213

   //Only one start at a time changes the endpoint. A stop can be requested at any time. If a start has already passed its check
   //for a stop, the stop waits for that start before it tears anything down or releases the process lock.
   readonly CancellationTokenSource _startupCancellation = new();
#pragma warning disable CA2213 // The endpoint never requests AvailableWaitHandle, so the semaphore owns no OS handle. Disposing it would break concurrent and later starts and stops.
   readonly SemaphoreSlim _lifecycleGate = new(1, 1);
#pragma warning restore CA2213
   internal Task StopCompletion => _engine.StopCompletion;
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

   ///<inheritdoc/>
   public IRootResolver ServiceLocator { get; }

   ///<summary>The address the endpoint listens at. Null while it is not listening.</summary>
   public EndpointAddress? Address => _transportServer.Address;

   ///<inheritdoc/>
   public bool IsRunning => _isListening && _isSending;

   ///<inheritdoc/>
   public Task Stopped => _engine.Stopped;

   ///<inheritdoc/>
   public async Task StartAsync(CancellationToken cancellationToken = default)
   {
      State.Assert(Transaction.Current == null,
                   $"Endpoint '{_configuration.Name}' ({Id}) cannot be started inside a transaction, because a rollback could not undo the start. Nothing has been started. Start it outside the transaction.");
      var hadStopStartedBeforeCall = _engine.HasStopStarted;
      Task? stopping;
      try
      {
         //What the start leaves running must run outside any TransactionScope of the caller, because it outlives the scope. That
         //includes a scope that suppresses the transaction.
         stopping = await Task.RunOutsideTransactionScopeAsync(() => RunStartupUnlessStoppingAsync(hadStopStartedBeforeCall, cancellationToken)).caf();
      }
      catch(OperationCanceledException cancellation) when(cancellationToken.IsCancellationRequested)
      {
         //A cancelled start leaves no partly started endpoint. It stops the endpoint as a forced stop does, which releases
         //everything that the start acquired, and the process lock last. Only then does it report the cancellation.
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
         //A failed start is undone like a cancelled one: what it had started is stopped, and the endpoint's disposal releases the
         //rest.
         this.Log().Info($"Endpoint '{_configuration.Name}' ({Id}) stopping: its start failed");
         await StopAfterFailedStartAsync(failure, cancellationToken).caf();
         throw;
      }

      if(stopping == null) return;
      //This throws if the stop failed or timed out. It is awaited without holding the lifecycle gate, because another caller
      //needs the gate to force the stop.
      await stopping.caf();
      State.Assert(false, $"Endpoint '{_configuration.Name}' ({Id}) has stopped. A stopped endpoint cannot be started again. Build a new endpoint from its declaration instead.");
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

   async Task<Task?> RunStartupUnlessStoppingAsync(bool hadStopStartedBeforeCall, CancellationToken cancellationToken)
   {
      await _lifecycleGate.WaitAsync(cancellationToken).caf();
      try
      {
         if(HasStopInterruptedStart()) throw new OperationCanceledException($"The start of endpoint '{_configuration.Name}' ({Id}) was interrupted before its work began, because the endpoint has begun to stop.");
         ThrowIfDisposed();
         if(_engine.CurrentStopAttempt is {} stopping) return stopping;

         using var startupCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _startupCancellation.Token);
         await StartListeningAsync(startupCancellation.Token).caf();
         await AnnounceAddressAsync(startupCancellation.Token).caf();
         await StartSendingAsync(startupCancellation.Token).caf();
         CompleteStartupUnlessInterrupted(cancellationToken);
         return null;
      }
      finally { _lifecycleGate.Release(); }

      //If another start has completed, there is nothing to interrupt: the endpoint cannot be started again, whether it is running or stopping.
      bool HasStopInterruptedStart() => _engine.HasStopStarted && !hadStopStartedBeforeCall && !_startCompleted;
   }

   //The token that the start's steps observe can be cancelled later than the stop is requested, or the caller's token cancelled, because
   //CancellationTokenSource.CancelAsync runs its callbacks on the thread pool. So the last step may end before that.
   void CompleteStartupUnlessInterrupted(CancellationToken cancellationToken) => _startupCompletionLock.Locked(() =>
   {
      cancellationToken.ThrowIfCancellationRequested();
      if(_engine.HasStopStarted) throw new OperationCanceledException($"The start of endpoint '{_configuration.Name}' ({Id}) was interrupted as it completed, because the endpoint has begun to stop.");
      _startCompleted = true;
   });

   async Task StartListeningAsync(CancellationToken cancellationToken)
   {
      State.Assert(!_isListening);
      //refactor: Every lifecycle step of every endpoint, here and in the other start and stop phases, is logged at Information,
      //   which a console logger shows by default: a process hosting a few endpoints prints a dozen lines at each start and stop.
      //   Debug would suit steps that go as planned. (website-and-docs, 2026-11-24)
      this.Log().Info($"Endpoint '{_configuration.Name}' ({Id}) starting to listen");

      //The claim comes first, because it decides whether this process may run the endpoint. If the claim is rejected, this throws
      //while nothing has started, so there is nothing to stop. Whatever the outcome of the claim, including cancellation, the
      //endpoint either holds the lock, which the stop releases, or holds nothing.
      cancellationToken.ThrowIfCancellationRequested();
      await ClaimProcessLockAsync(cancellationToken).caf();
      _isListening = true;

      cancellationToken.ThrowIfCancellationRequested();
      await _peerRegistry.StartAsync(cancellationToken).caf();
      await OpenInboxAndStartOutboxAsync(cancellationToken).caf();
      //The claim callbacks run after the endpoint has loaded its known peers and its storage is ready. So what they publish or
      //send is delivered as from any other unit of work. They run before the endpoint handles anything. So its handlers find what
      //the callbacks prepared, such as the data that a store loads first.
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

      //The router maintains a connection to each endpoint in the registry except this one. Routes lead only to other endpoints.
      //This endpoint executes inline the tommands that its handler map contains, and runs its own tevent handlers in the
      //publisher's transaction. The listening phase has already run. So the transport server has an address, and the exactly-once
      //tier has initialized its storage, from which the connections' exactly-once streams load their recovery backlogs when
      //delivery starts.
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
      if(_addressAnnouncement.IsAnnounced) this.Log().Info($"Endpoint '{_configuration.Name}' ({Id}) retracting address");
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
   ///<inheritdoc/>
   public async Task AwaitReadinessAsync(ReadinessTypes readinessTypes, CancellationToken cancellationToken = default, TimeSpan? timeout = null)
#pragma warning restore CA1068
   {
      ThrowIfDisposed();
      //This throws at once instead of waiting. Readiness depends on other endpoints, and the router discovers none until the
      //endpoint has started to send. If the endpoint hasn't started, the wait would time out with a message that blames the
      //deployment, although the mistake is the order of startup in the application.
      State.Assert(IsRunning, () => "Readiness can be awaited only on a started endpoint. Start the endpoint, or the host that owns it, first.");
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

   ///<inheritdoc/>
   public async Task StopAsync(CancellationToken cancellationToken = default)
   {
      _engine.AssertStopAllowed(UnitOfWorkId.Current, $"{nameof(IEndpoint)}.{nameof(IEndpoint.StopAsync)}", $"endpoint '{_configuration.Name}' ({Id})");
      await _engine.StartOrJoinStopAsync(LocalTessagingEngine.StopTrigger.ExplicitStop, cancellationToken).caf();
   }

   ///<inheritdoc/>
   public async Task HandOverToSuccessorAsync(TimeSpan successorAnnouncementTimeout, CancellationToken cancellationToken = default)
   {
      Argument.Assert(successorAnnouncementTimeout > TimeSpan.Zero, $"The timeout for the successor to announce the endpoint must be positive, but it is {successorAnnouncementTimeout}.");
      _engine.AssertStopAllowed(UnitOfWorkId.Current, $"{nameof(IEndpoint)}.{nameof(IEndpoint.HandOverToSuccessorAsync)}", $"endpoint '{_configuration.Name}' ({Id})");
      ExpectSuccessor(successorAnnouncementTimeout);
      await _engine.StartOrJoinStopAsync(LocalTessagingEngine.StopTrigger.ExplicitStop, cancellationToken).caf();
   }

   private protected void ExpectSuccessor(TimeSpan successorAnnouncementTimeout) => _addressAnnouncement.ExpectSuccessor(successorAnnouncementTimeout);

   internal bool HasStoppedOnInternalFatalFailure => _engine.HasStoppedOnInternalFatalFailure;

   private protected virtual string DescribeProcessLock(IReadOnlyList<Exception> reportedFailures) => "This endpoint has no process lock.";

   ///<summary>Stops the endpoint, unless it has already stopped, and releases its resources. See<br/>
   /// <see cref="IEndpoint"/>.</summary>
   public ValueTask DisposeAsync() => new(DisposeWithinStopTimeoutAsync(null));

   internal Task? Disposal => Volatile.Read(ref _disposal)?.Task;

   internal async Task DisposeWithinStopTimeoutAsync(Action<Task>? onTimeout)
   {
      if(!StopCompletion.IsCompleted)
         _engine.AssertStopAllowed(UnitOfWorkId.Current, nameof(IAsyncDisposable.DisposeAsync), $"endpoint '{_configuration.Name}' ({Id})");

      if(Disposal is {} startedDisposal && (onTimeout == null || StopCompletion.IsCompleted))
      {
         await startedDisposal.caf();
         return;
      }

      this.Log().Info($"Endpoint '{_configuration.Name}' ({Id}) disposing");
      //If the caller stopped the endpoint first, this completes synchronously, so the container's disposal below starts on the
      //calling thread. A caller whose components must be disposed on a specific thread stops the endpoint first for that reason
      //(see IEndpoint.StopAsync).
      var stopping = _engine.StartOrJoinStopAsync(LocalTessagingEngine.StopTrigger.Disposal, CancellationToken.None);
      await stopping.caf(ConfigureAwaitOptions.SuppressThrowing);
      var disposal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      var previous = Interlocked.CompareExchange(ref _disposal, disposal, null);
      if(!StopCompletion.IsCompleted)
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
         await StopCompletion.caf(ConfigureAwaitOptions.SuppressThrowing);
         await ReleaseResourcesAsync(timedOutAttempt).caf();
      }));
      await release.caf(ConfigureAwaitOptions.SuppressThrowing);
      disposal.SetFromTask(release);
      if(disposal.Task.Exception is {} failure) _backgroundExceptionReporter.ReportException(failure.InnerExceptions.Single());
      if(disposal.Task.IsCanceled) _backgroundExceptionReporter.ReportException(new TaskCanceledException(disposal.Task));
   }

   async Task ReleaseResourcesAsync(Task? timedOutAttempt = null)
   {
      var containerDisposal = DisposeContainerAndReleaseProcessLockOnceAsync(reportStep: static _ => {});
      await containerDisposal.caf(ConfigureAwaitOptions.SuppressThrowing);
      await _engine.StopOnFatalFailureTask.caf();
      ThrowDisposalFailures(containerDisposal, timedOutAttempt);
   }

   private protected async Task DisposeContainerAndReleaseProcessLockOnceAsync(Action<string> reportStep)
   {
      if(Interlocked.Exchange(ref _containerDisposalStarted, 1) != 0)
      {
         await _containerDisposed.Task.caf();
         return;
      }

      try
      {
         //The container disposes the transport server together with the other components it created. The stop's phases have
         //already stopped the server, so its disposal uses none of those components, such as the request handler map.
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
      failures.ThrowIfAny($"Endpoint '{_configuration.Name}' ({Id}) was disposed with several failures. They are listed in this order: failures of its stop that no other call has reported, failures to release its resources, and failures on background threads.");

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
