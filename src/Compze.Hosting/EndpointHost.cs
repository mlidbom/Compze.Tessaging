using System.Transactions;
using Compze.Internals.Contracts;
using Compze.DependencyInjection.Abstractions;
using Compze.Hosting._private;
using Compze.Internals.Logging;
using Compze.Internals.SystemBX.ThreadingBX.TasksBX;
using Compze.Internals.TransactionsBX;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging._internal.SystemBX.TransactionsBX;
using Compze.Threading.Tasks;

namespace Compze.Hosting;

///<summary>Builds, starts and disposes several endpoints together, in one process. See<br/>
/// <see cref="IEndpointHost"/>. Create one with<br/>
/// <see cref="Production.Create(Func{IContainerBuilder}, IEndpointEnvironment)"/>. In tests, use<br/>
/// <c>TestingEndpointHost</c>, in Compze.Tessaging.Hosting.Testing.</summary>
public class EndpointHost : IEndpointHost
{
   readonly Func<IContainerBuilder> _containerFactory;
   readonly List<Endpoint> _endpoints = [];
   ///<inheritdoc/>
   public IReadOnlyList<IEndpoint> Endpoints => _endpoints;

   ///<summary>Creates a host. It has no <see cref="Environment"/> until a derived class sets one.</summary>
   ///<param name="containerFactory">Creates a new container builder for each endpoint.</param>
   protected EndpointHost(Func<IContainerBuilder> containerFactory) => _containerFactory = containerFactory;

   ///<summary>The environment that endpoints are built in, unless they are registered with another.</summary>
   ///<exception cref="InvalidOperationException">The host was created without an environment.</exception>
   public IEndpointEnvironment Environment
   {
      get
      {
         State.Assert(field is not null, () => $"This host was created without an {nameof(IEndpointEnvironment)}, and building an endpoint-declaration takes one: create the host with EndpointHost.Production.Create(containerFactory, environment).");
         return field!;
      }
      protected set;
   }

   ///<summary>Creates hosts for production.</summary>
   public static class Production
   {
      ///<summary>Creates a host without an environment. Each endpoint must be registered with an environment of<br/>
      /// its own.</summary>
      ///<param name="containerFactory">Creates a new container builder for each endpoint.</param>
      public static IEndpointHost Create(Func<IContainerBuilder> containerFactory) => new EndpointHost(containerFactory);

      ///<summary>Creates a host that builds its endpoints in <paramref name="environment"/>.</summary>
      ///<param name="containerFactory">Creates a new container builder for each endpoint.</param>
      ///<param name="environment">The transport, discovery and domain database of the endpoints.</param>
      public static IEndpointHost Create(Func<IContainerBuilder> containerFactory, IEndpointEnvironment environment) =>
         new EndpointHost(containerFactory) { Environment = environment };
   }

   TEndpoint RegisterEndpoint<TEndpoint>(Func<IContainerBuilder, TEndpoint> composeEndpoint) where TEndpoint : Endpoint
   {
      var endpoint = composeEndpoint(_containerFactory());
      _endpoints.Add(endpoint);
      return endpoint;
   }

   ///<inheritdoc/>
   public ExactlyOnceEndpoint RegisterEndpoint(IExactlyOnceEndpointDeclaration declaration) => RegisterEndpoint(declaration, Environment);

   ///<inheritdoc/>
   public BestEffortEndpoint RegisterEndpoint(IBestEffortEndpointDeclaration declaration) => RegisterEndpoint(declaration, Environment);

   ///<inheritdoc/>
   public ExactlyOnceEndpoint RegisterEndpoint(IExactlyOnceEndpointDeclaration declaration, IEndpointEnvironment environment) =>
      RegisterEndpoint(containerBuilder => declaration.Build(containerBuilder, GetBuildEnvironment(environment)));

   ///<inheritdoc/>
   public BestEffortEndpoint RegisterEndpoint(IBestEffortEndpointDeclaration declaration, IEndpointEnvironment environment) =>
      RegisterEndpoint(containerBuilder => declaration.Build(containerBuilder, GetBuildEnvironment(environment)));

   internal virtual IEndpointEnvironment GetBuildEnvironment(IEndpointEnvironment registeredEnvironment) => registeredEnvironment;

   bool _isStarted;
   readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
   Task? _fatalStopMonitor;

   ///<inheritdoc/>
   public Task Stopped => _stopped.Task;

   ///<inheritdoc/>
   public async Task StartAsync(CancellationToken cancellationToken = default)
   {
      State.Assert(Transaction.Current == null,
                   () => "The host was started inside a transaction, and starting its endpoints can't take part in one: it claims each endpoint, announces it and begins to handle tessages, none of which a rollback would undo. Nothing has started. Start it outside the transaction.");
      State.Assert(!_isStarted, Endpoints.None(endpoint => endpoint.IsRunning));
      this.Log().Info($"Starting with {Endpoints.Count} endpoint(s)");

      var starts = EndpointOperationBatch.Run("start", _endpoints, endpoint => endpoint.StartAsync(cancellationToken));
      await starts.AwaitCompletionAsync().caf();
      if(!starts.Succeeded) throw await RollBackStartupAsync(starts, cancellationToken).caf();

      _isStarted = true;
      //The monitor must run outside any TransactionScope of the caller, because it outlives the scope. That includes a scope that
      //suppresses the transaction.
      IReadOnlyList<Endpoint> startedEndpoints = [.._endpoints];
      _fatalStopMonitor = Task.RunOutsideTransactionScopeAsync(() => StopRemainingEndpointsOnFailureAsync(startedEndpoints));
   }

   async Task<Exception> RollBackStartupAsync(EndpointOperationBatch starts, CancellationToken cancellationToken)
   {
      var wasCancelled = cancellationToken.IsCancellationRequested;
      this.Log().Info($"Stopping the endpoints that started: the host's start {(wasCancelled ? "was cancelled" : "failed")}");
      var stops = EndpointOperationBatch.Run("stop", starts.SuccessfulEndpoints, endpoint => endpoint.StopAsync(cancellationToken));
      await stops.AwaitCompletionAsync().caf();
      return wasCancelled ? CreateStartupCancellationException() : EndpointOperationFailure.CreateAggregateException([..starts.Failures, ..stops.Failures]);

      Exception CreateStartupCancellationException()
      {
         EndpointOperationFailure[] failures = [..starts.Failures.Concat(stops.Failures).Where(it => !it.WasCancelled)];
         return failures.Length > 0
                   ? EndpointOperationFailure.CreateAggregateException(failures, context: "The host's start was cancelled")
                   : new OperationCanceledException("The host's start was cancelled, and its endpoints have stopped.", cancellationToken);
      }
   }

   async Task StopRemainingEndpointsOnFailureAsync(IReadOnlyList<Endpoint> endpoints)
   {
      var pending = endpoints.ToDictionary(endpoint => endpoint.Stopped);
      Task? remainingStops = null;
      while(pending.Count > 0)
      {
         var stopped = await Task.WhenAny(pending.Keys).caf();
         var endpoint = pending[stopped];
         pending.Remove(stopped);
         if(!stopped.IsFaulted) continue;

         if(endpoint.HasReportedFatalFailureBeforeStopCompletion) _stopped.TrySetException(stopped.Exception!.InnerExceptions);
         if(remainingStops != null) continue;
         //todo:review: whether a host should stop its other endpoints when one stops on a failure is to be considered. They may
         //   well go on alone, as endpoints in processes of their own would. Accepted for now (Magnus, 2026-11-29).
         this.Log().Critical(stopped.Exception!, "An endpoint stopped on a failure: stopping the host's other endpoints.");
         remainingStops = Task.WhenAll(endpoints.Where(other => !other.Stopped.IsCompleted).Select(other => other.StopAsync()));
      }

      if(remainingStops != null) await remainingStops.caf(ConfigureAwaitOptions.SuppressThrowing);
      var failures = endpoints.SelectMany(endpoint => endpoint.Stopped.Exception?.InnerExceptions.AsEnumerable() ?? []).ToArray();
      if(failures.Length > 0) _stopped.TrySetException(failures);
      else _stopped.TrySetResult();
   }

   bool _disposed;
   Task? _releaseAfterTimeout;
#pragma warning disable CA2213 // The semaphore owns no OS handle, because AvailableWaitHandle is never requested. A repeated disposal can still enter the gate.
   readonly SemaphoreSlim _disposalGate = new(1, 1);
#pragma warning restore CA2213

   ///<summary>Disposes the endpoints and the host. Called by <see cref="DisposeAsync()"/>.</summary>
   ///<param name="disposing">Always true.</param>
   protected virtual ValueTask DisposeAsync(bool disposing) => new(DisposeEndpointsAndHostAsync());

   internal async Task DisposeEndpointsAndHostAsync(Func<Task>? beforeStopping = null)
   {
      await _disposalGate.WaitAsync().caf();
      try
      {
         if(_releaseAfterTimeout != null)
         {
            await _releaseAfterTimeout.caf();
            return;
         }
         if(_disposed) return;
         this.Log().Info("Disposing");
         _isStarted = false;

         var failures = new FailureGatherer();
         if(beforeStopping != null) await failures.RunAsync(beforeStopping).caf();
         var deferred = new Task?[_endpoints.Count];
         var attempts = Task.WhenAll(_endpoints.Select((endpoint, index) => endpoint.DisposeWithinStopTimeoutAsync(release => deferred[index] = release)));
         await failures.RunAsync(attempts.WithAggregateExceptionsAsync).caf();

         //A disposal rejected in a unit of work leaves that endpoint running. Its owner must retry outside the unit of work.
         if(_endpoints.Where((_, index) => deferred[index] == null).All(it => it.Disposal is { IsCompleted: true }))
         {
            _disposed = true;
            if(deferred.Any(it => it != null))
            {
               _releaseAfterTimeout = ReleaseAfterTimeoutAsync(deferred.OfType<Task>());
               _ = ReportFailureAsync(_releaseAfterTimeout);
            }
            else await failures.RunAsync(FinishDisposalAsync).caf();
         }
         failures.ThrowIfAny("Several failures disposing the endpoint host.");
      }
      finally { _disposalGate.Release(); }
   }

   Task ReleaseAfterTimeoutAsync(IEnumerable<Task> releases) =>
      Task.Run(() => TransactionScopeBX.SuppressAmbientAsync(() =>
         FailureGatherer.RunEachAsync("Several failures releasing the endpoint host after a stop timed out.",
                                      () => Task.WhenAll(releases).WithAggregateExceptionsAsync(),
                                      FinishDisposalAsync)));

   async Task ReportFailureAsync(Task release)
   {
      await release.caf(ConfigureAwaitOptions.SuppressThrowing);
      if(release.Exception is {} failure) this.Log().Error(failure, "Failed to release the endpoint host after a stop timed out.");
      if(release.IsCanceled) this.Log().Error(new TaskCanceledException(release), "Release of the endpoint host was cancelled.");
   }

   async Task FinishDisposalAsync()
   {
      if(_fatalStopMonitor == null) _stopped.TrySetResult();
      else await _fatalStopMonitor.caf();
      await ReleaseHostResourcesAsync().caf();
   }

   internal virtual Task ReleaseHostResourcesAsync() => Task.CompletedTask;

   ///<summary>Disposes the endpoints and the host. See <see cref="IEndpointHost"/>.</summary>
   public async ValueTask DisposeAsync() => await DisposeAsync(true).WithAggregateExceptionsAsync().caf();
}
