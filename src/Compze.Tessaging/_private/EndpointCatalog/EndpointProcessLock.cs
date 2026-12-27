using System.Collections.Concurrent;
using System.Globalization;
using System.Transactions;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Threading;
using Compze.Threading.Tasks;
using Compze.Internals.TransactionsBX;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Exceptions;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._internal.SqlLayer;

namespace Compze.Tessaging._private.EndpointCatalog;

static class EndpointProcessLockRegistrar
{
   internal static IComponentRegistrar EndpointProcessLock(this IComponentRegistrar @this, WaitTimeout? handoverTimeout) =>
      @this.Register(Singleton.For<EndpointProcessLock>()
                              .CreatedBy((ITessagingSqlLayer.IEndpointCatalogSqlLayer catalog,
                                          EndpointConfiguration endpoint,
                                          FatalFailures fatalFailures,
                                          TimeProvider clock)
                                            => new EndpointProcessLock(catalog, endpoint, fatalFailures, clock, handoverTimeout)));
}

class EndpointProcessLock
{
   static readonly TimeSpan HandoverRequestPollInterval = TimeSpan.FromMilliseconds(500);

   readonly ITessagingSqlLayer.IEndpointCatalogSqlLayer _catalog;
   readonly EndpointConfiguration _endpoint;
   readonly FatalFailures _fatalFailures;
   readonly TimeProvider _clock;
   readonly WaitTimeout? _handoverTimeout;

   IAsyncDisposable? _hold;
   internal bool IsHeld => Volatile.Read(ref _hold) != null &&
                           (!_fatalFailures.FirstReported.IsCompleted || !_fatalFailures.Reported.Any(it => it is EndpointProcessLockSessionLostException));

   internal string DescribeHold(IReadOnlyList<Exception> reportedFailures)
   {
      if(reportedFailures.Any(failure => failure is EndpointProcessLockSessionLostException)) return "Loss of the endpoint's process lock has been reported.";
      return IsHeld ? "The endpoint's process lock is still held according to its last confirmed state."
                    : "The endpoint cannot confirm that its process lock is held.";
   }

   internal EndpointProcessLock(ITessagingSqlLayer.IEndpointCatalogSqlLayer catalog,
                                EndpointConfiguration endpoint,
                                FatalFailures fatalFailures,
                                TimeProvider clock,
                                WaitTimeout? handoverTimeout)
   {
      _catalog = catalog;
      _endpoint = endpoint;
      _fatalFailures = fatalFailures;
      _clock = clock;
      _handoverTimeout = handoverTimeout;
   }

   internal bool IsProcessHandoverEnabled => _handoverTimeout != null;

   internal TimeSpan HandoverTimeout => _handoverTimeout._assert().NotNull().Value;

   internal static string GetLockName(string endpointName) => $"Compze.Tessaging.Endpoint:{endpointName}";

   string LockName => GetLockName(_endpoint.Name);

   public async Task AcquireAsync(CancellationToken cancellationToken) =>
      await TransactionScopeBX.ExecuteAsync(async () =>
      {
         await _catalog.InitAsync().caf();
         await RegisterEndpointAsync().caf();
         //The lock records its holder before returning the handle. EndpointProcessLock.GetHolderDescriptionAsync
         //describes when the holder record can still be absent.
         if(_handoverTimeout is {} handoverTimeout) await TakeLockWithHandoverAsync(handoverTimeout, cancellationToken).caf();
         else await TakeLockAsync().caf();
      }, TransactionScopeOption.Suppress).caf();

   async Task TakeLockAsync()
   {
      if(await _catalog.TryTakeProcessLockAsync(LockName, Purpose, ReportLockLoss).caf() is not {} hold)
         throw new EndpointAlreadyRunningInAnotherProcessException(
            $"Endpoint '{_endpoint.Name}' ({_endpoint.Id}) is already running in another process: its process lock {await GetDatabaseDescriptionAsync().caf()} is held {await GetHolderDescriptionAsync().caf()}. "
          + "An endpoint can run in only one process at a time. Waiting does not help: the lock is released automatically when a process ends, so that process is still running. "
          + "The usual cause is that the endpoint has been deployed twice. "
          + $"To let one process take the endpoint over from another, declare {nameof(ExactlyOnceEndpointBuilder)}.{nameof(ExactlyOnceEndpointBuilder.EnableProcessHandover)} in both.");
      TrackLockHandle(hold);
   }

   async Task TakeLockWithHandoverAsync(WaitTimeout timeout, CancellationToken cancellationToken)
   {
      var takeOutcome = await _catalog.TryTakeProcessLockWithHandoverAsync(LockName, Purpose, timeout, ReportLockLoss, cancellationToken).caf();
      if(takeOutcome.Hold is {} hold)
      {
         TrackLockHandle(hold);
         return;
      }

      var databaseDescription = await GetDatabaseDescriptionAsync().caf();
      var holderDescription = await GetHolderDescriptionAsync().caf();
      throw new EndpointAlreadyRunningInAnotherProcessException(takeOutcome.RequestDuration is {} requestDuration
         ? $"Endpoint '{_endpoint.Name}' ({_endpoint.Id}) is still running in another process, which did not hand over the endpoint within {FormatSeconds(requestDuration)} of this process's request: "
         + $"its process lock {databaseDescription} is still held {holderDescription}. The running process responds to a request only if it "
         + $"declares {nameof(ExactlyOnceEndpointBuilder)}.{nameof(ExactlyOnceEndpointBuilder.EnableProcessHandover)}. It then runs the work that it declares "
         + $"with {nameof(ExactlyOnceEndpointBuilder.OnHandoverRequested)}, stops the endpoint, disposes the endpoint's container and releases the lock. This can take longer than the timeout: "
         + "besides the time for that work, up to 30 seconds to stop, and up to two minutes to dispose the container."
         : $"Endpoint '{_endpoint.Name}' ({_endpoint.Id}) is still running in another process. This process could not request the endpoint within its timeout of {FormatSeconds(timeout.Value)}: "
         + "only one process can request it at a time, and the request of another process was in progress the whole time. "
         + $"The endpoint's process lock {databaseDescription} is held {holderDescription}.");

      static string FormatSeconds(TimeSpan time) => string.Create(CultureInfo.InvariantCulture, $"{time.TotalSeconds:0.#} seconds");
   }

   void TrackLockHandle(IAsyncDisposable hold)
   {
      _hold = hold;
      ProcessLockHandles.TryAdd(hold, 0);
   }

   async Task<string> GetDatabaseDescriptionAsync() => $"in the domain database {await _catalog.GetDatabaseDescriptionAsync().caf()}";

   async Task<string> GetHolderDescriptionAsync() =>
      await _catalog.FindProcessLockHolderAsync(LockName).caf()
   ?? "by a process that is not recorded as its holder (either it has just taken the lock, or its record no longer exists, "
    + "for example because the domain database was emptied while the process held the lock, as when a database pool empties a database that a test still uses)";

   string Purpose => $"running the endpoint {_endpoint.Name}";

   internal async Task<string> AwaitHandoverRequestAsync(CancellationToken cancellationToken) =>
      (await PollUntilAsync(condition: requester => requester != null, cancellationToken).caf())._assert().NotNull();

   internal async Task AwaitHandoverRequestEndAsync(CancellationToken cancellationToken) =>
      await PollUntilAsync(condition: requester => requester == null, cancellationToken).caf();

   async Task<string?> PollUntilAsync(Func<string?, bool> condition, CancellationToken cancellationToken)
   {
      var pollFailures = CreatePollFailureReporter();
      while(true)
      {
         await Task.Delay(HandoverRequestPollInterval, _clock, cancellationToken).caf();
         var result = await PollForHandoverRequestAsync(pollFailures, cancellationToken).caf();
         if(result.Succeeded && condition(result.Requester)) return result.Requester;
      }
   }

   async Task<HandoverRequestPollResult> PollForHandoverRequestAsync(IDeduplicatingFailureReporter pollFailures, CancellationToken cancellationToken)
   {
      try
      {
         var requester = await _catalog.FindProcessLockRequesterAsync(LockName, cancellationToken).caf();
         pollFailures.ReportSuccess();
         return HandoverRequestPollResult.Success(requester);
      }
#pragma warning disable CA1031 // Report repeated poll failures once and retry at the next interval.
      catch(Exception failure)
#pragma warning restore CA1031
      {
         //When the token cancels a statement, a database driver may throw an exception of its own, as SqlClient does with a
         //SqlException.
         cancellationToken.ThrowIfCancellationRequested();
         pollFailures.Report(failure);
         return HandoverRequestPollResult.Failure;
      }
   }

   sealed class HandoverRequestPollResult
   {
      internal static readonly HandoverRequestPollResult Failure = new(succeeded: false, requester: null);

      internal static HandoverRequestPollResult Success(string? requester) => new(succeeded: true, requester);

      HandoverRequestPollResult(bool succeeded, string? requester)
      {
         Succeeded = succeeded;
         Requester = requester;
      }

      internal bool Succeeded { get; }

      internal string? Requester { get; }
   }

   IDeduplicatingFailureReporter CreatePollFailureReporter() =>
      IDeduplicatingFailureReporter.New(
         onFailure: failure => this.Log().Error(failure, $"Endpoint '{_endpoint.Name}' ({_endpoint.Id}) failed to check whether another process requests the endpoint. It checks this every {HandoverRequestPollInterval}. Consecutive identical failures are logged only once. The next successful check is logged too."),
         onRecovery: () => this.Log().Info($"Endpoint '{_endpoint.Name}' ({_endpoint.Id}) can check again whether another process requests the endpoint."));

   //The process owns the lock until it is explicitly released. If a stop can't wait for its writers to end, the endpoint may be
   //garbage collected while they still run. These references prevent its lock file or database connection from being finalized
   //then.
   static readonly ConcurrentDictionary<IAsyncDisposable, byte> ProcessLockHandles = new(ReferenceEqualityComparer.Instance);

   public async Task ReleaseAsync()
   {
      if(_hold == null) return;
      var hold = _hold;
      _hold = null;

      //The next holder overwrites the record. Only a process rejected while the lock is held reads it.
      await hold.DisposeAsync().caf();
      ProcessLockHandles.TryRemove(hold, out _);
   }

   async Task RegisterEndpointAsync()
   {
      var entry = await _catalog.GetEntryByNameAsync(_endpoint.Name).caf();
      if(entry == null)
      {
         await AssertEndpointIdAvailableAsync().caf();
         if(await _catalog.TryInsertEntryAsync(_endpoint.Name, _endpoint.Id, _clock.GetUtcNow().UtcDateTime).caf()) return;
         //Another process created the entry at the same time. The assertion below still checks its endpoint id.
         entry = (await _catalog.GetEntryByNameAsync(_endpoint.Name).caf())._assert().NotNull();
      }

      State.Assert(entry.EndpointId == _endpoint.Id,
                   $"The endpoint name '{_endpoint.Name}' is already used by another endpoint ({entry.EndpointId}) in the endpoint catalog of this domain database. An endpoint's name must be unique in its domain database, because it is the prefix of the endpoint's tables.");
   }

   async Task AssertEndpointIdAvailableAsync()
   {
      var existingRegistration = await _catalog.GetEntryByEndpointIdAsync(_endpoint.Id).caf();
      State.Assert(existingRegistration == null,
                   $"The endpoint id {_endpoint.Id} is registered in the endpoint catalog of this domain database with the name '{existingRegistration!.EndpointName}', but this endpoint has the name '{_endpoint.Name}'. The name is the prefix of the endpoint's tables, so the endpoint cannot use its existing tables with a new name. Use the registered name, or decommission the old storage before you rename the endpoint.");
   }

   void ReportLockLoss(Exception sessionLoss) =>
      _fatalFailures.Report(new EndpointProcessLockSessionLostException(_endpoint, sessionLoss));
}
