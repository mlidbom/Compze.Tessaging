using Compze.Internals.Logging;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.Discovery._internal;
using Compze.Tessaging.Typermedia;
using Compze.Threading;
using Compze.Threading.Tasks;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._private.Routing;

sealed partial class EndpointDiscovery : IAsyncDisposable
{
   static readonly TimeSpan RegistryReadInterval = TimeSpan.FromSeconds(1);

   static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(15);

   readonly IEndpointRegistry _registry;
   readonly IReadOnlySet<EndpointAddress> _ignoredAddresses;
   readonly IEndpointInformationQueryTransport _transport;
   readonly ITypeMap _typeMap;
   readonly IDiscoveredEndpoints _endpoints;
   readonly TimeProvider _clock;
   readonly CancellationTokenSource _stopping = new();
   readonly DedicatedThread _loopThread = new("Compze.Tessaging endpoint discovery");
   readonly IMonitor _disposalLock = IMonitor.New();
   Task? _stopped;
   Task _loop = Task.CompletedTask;

   readonly Dictionary<EndpointAddress, Query> _pendingQueries = [];

   readonly HashSet<EndpointAddress> _recentlyQueriedAddresses = [];

   readonly Dictionary<EndpointId, long> _lastQueryNumbersAtConnect = [];
   long _lastQueryNumber;

   readonly HashSet<EndpointAddress> _untriedAddresses = [];

   IReadOnlyDictionary<EndpointAddress, PeerExchangeFailedException> _failures = new Dictionary<EndpointAddress, PeerExchangeFailedException>();
   readonly IDeduplicatingFailureReporter<EndpointAddress> _failureReporter;

   internal EndpointDiscovery(IEndpointRegistry registry, IReadOnlySet<EndpointAddress> ignoredAddresses, IEndpointInformationQueryTransport transport, ITypeMap typeMap, IDiscoveredEndpoints endpoints, TimeProvider clock, ConnectionLog log)
   {
      _registry = registry;
      _ignoredAddresses = ignoredAddresses;
      _transport = transport;
      _typeMap = typeMap;
      _endpoints = endpoints;
      _clock = clock;
      _failureReporter = IDeduplicatingFailureReporter.New<EndpointAddress>(
         onFailure: (address, failure) => log.ReportFailure(this.Log(), failure, $"Connecting to registered endpoint address {address.Uri} failed. This is retried every {RegistryReadInterval.TotalSeconds:0.#} s. Consecutive identical failures are logged only once. The next successful connection is logged too."),
         onRecovery: address => log.Report(this.Log(), $"Connecting to registered endpoint address {address.Uri} succeeds again."));
   }

   internal long LastQueryNumber => Volatile.Read(ref _lastQueryNumber);

   internal IReadOnlyDictionary<EndpointAddress, Exception> FailedConnections =>
      Volatile.Read(ref _failures).ToDictionary(it => it.Key, it => it.Value.Cause);

   internal async Task ConnectToRegisteredEndpointsAsync(CancellationToken cancellationToken)
   {
      using var stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stopping.Token);
      await ReconcileAsync(stopping.Token).caf();
      _untriedAddresses.UnionWith(_pendingQueries.Keys);
      while(_untriedAddresses.Count > 0)
      {
         await _loopThread.SwitchToThread();
         AwaitRegistryChangeOrQueryOutcome(stopping.Token);
         stopping.Token.ThrowIfCancellationRequested();
         await ReconcileAsync(stopping.Token).caf();
      }
   }

   internal void StartLoop(Action<Exception> onFailed) => _loop = SurfaceFailureAsync(RunLoopAsync, onFailed);

   internal void Start(Action onConnectedToRegisteredEndpoints, Action<Exception> onFailed) => _loop = SurfaceFailureAsync(async () =>
   {
      await _loopThread.SwitchToThread();
      await ConnectToRegisteredEndpointsAsync(_stopping.Token).caf();
      onConnectedToRegisteredEndpoints();
      await RunLoopAsync().caf();
   }, onFailed);

   async Task RunLoopAsync()
   {
      while(true)
      {
         await _loopThread.SwitchToThread();
         AwaitRegistryChangeOrQueryOutcome(_stopping.Token);
         if(_stopping.IsCancellationRequested) return;
         //todo: Recording an advertisement in an exactly-once endpoint's database, and waiting for the send loops of a dropped connection, go on in
         //   the thread pool. So a synchronous call from an endpoint to one it hasn't discovered yet can still need a free pool thread, though the call
         //   itself waits without one. A client's never does. Accepted when synchronous calls were built, 2026-12-03: not designed.
         await ReconcileAsync(_stopping.Token).caf();
      }
   }

   async Task SurfaceFailureAsync(Func<Task> run, Action<Exception> onFailed)
   {
      try { await run().caf(); }
      catch(OperationCanceledException) when(_stopping.IsCancellationRequested) {}
#pragma warning disable CA1031 //Any failure of the loop is passed to the router, which determines what to do about it.
      catch(Exception failure)
#pragma warning restore CA1031
      {
         onFailed(failure);
      }
   }

   public async ValueTask DisposeAsync()
   {
      await _disposalLock.Locked(() => _stopped ??= StopAsync()).caf();
      _loopThread.Dispose();
      _stopping.Dispose();
   }

   async Task StopAsync()
   {
      await _stopping.CancelAsync().caf();
      await _loop.caf();
      await Task.WhenAll(_pendingQueries.Values.Select(it => it.Ended)).caf();
   }

   void AwaitRegistryChangeOrQueryOutcome(CancellationToken stopping)
   {
      using var wakeCancellation = CancellationTokenSource.CreateLinkedTokenSource([stopping, .._pendingQueries.Values.Select(it => it.OutcomeAvailable)]);
      //todo: An address that is announced or retracted between ReconcileAsync's read of the registry and this wait is noticed only once RegistryReadInterval has
      //   passed, since our registries compare with what they list as the wait begins. To notice it at once, the wait must be given what was read last, which
      //   IEndpointRegistry.AwaitPossibleMembershipChange can't be, and an interface of our own registries, such as ICancellableEndpointRegistry, could.
      try { _registry.AwaitPossibleMembershipChange(RegistryReadInterval, wakeCancellation.Token); }
      catch(OperationCanceledException) when(wakeCancellation.IsCancellationRequested) {} //A registry may throw when its token is cancelled, instead of returning. The wait has ended in either case.
      if(!_pendingQueries.Values.Any(it => it.IsOutcomeAvailable)) _recentlyQueriedAddresses.Clear();
   }

   async Task ReconcileAsync(CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();
      var registeredAddresses = ReadRegisteredAddresses(cancellationToken);
      _untriedAddresses.IntersectWith(registeredAddresses);
      RemoveFailuresOfUnregisteredAddresses(registeredAddresses);
      await _endpoints.DropUnregisteredAsync(registeredAddresses).caf();

      foreach(var query in _pendingQueries.Values.Where(it => it.IsOutcomeAvailable).OrderBy(it => it.Number).ToList())
      {
         _pendingQueries.Remove(query.Address);
         if(registeredAddresses.Contains(query.Address)) await ProcessOutcomeAsync(query, cancellationToken).caf();
      }

      var candidates = registeredAddresses.Where(it => !_pendingQueries.ContainsKey(it) && !_recentlyQueriedAddresses.Contains(it)).ToList();
      foreach(var address in _endpoints.SelectAddressesToQuery(candidates, failedAddresses: _failures.Keys.ToHashSet()))
      {
         _pendingQueries.Add(address, StartQuery(address));
         _recentlyQueriedAddresses.Add(address);
      }
   }

   HashSet<EndpointAddress> ReadRegisteredAddresses(CancellationToken cancellationToken)
   {
      var addresses = _registry is ICancellableEndpointRegistry registry ? registry.ReadServerEndpointAddresses(cancellationToken) : _registry.ServerEndpointAddresses;
      return [..addresses.Where(it => !_ignoredAddresses.Contains(it))];
   }

   Query StartQuery(EndpointAddress address)
   {
      var number = _lastQueryNumber + 1;
      Volatile.Write(ref _lastQueryNumber, number);
      return Query.Start(address, number, _transport, _typeMap, new RemoteCallBudget(new RemoteCallDeadline(QueryTimeout, _clock), _clock), _stopping.Token);
   }

   async Task ProcessOutcomeAsync(Query query, CancellationToken cancellationToken)
   {
      if(!query.TryGetResult(out var result, out var failure))
      {
         RecordFailure(query.Address, failure);
         return;
      }

      if(query.Number <= _lastQueryNumbersAtConnect.GetValueOrDefault(result.Endpoint.Id))
      {
         _pendingQueries.Add(query.Address, StartQuery(query.Address));
         return;
      }

      _lastQueryNumbersAtConnect[result.Endpoint.Id] = _lastQueryNumber;
      await _endpoints.ConnectAsync(result, cancellationToken).caf();
      RecordSuccess(query.Address);
   }

   void RecordFailure(EndpointAddress address, PeerExchangeFailedException failure)
   {
      _untriedAddresses.Remove(address);
      _failureReporter.Report(address, failure);
      UpdateFailures(failures => failures[address] = failure);
   }

   void RecordSuccess(EndpointAddress address)
   {
      _untriedAddresses.Remove(address);
      _failureReporter.ReportSuccess(address);
      if(_failures.ContainsKey(address)) UpdateFailures(failures => failures.Remove(address));
   }

   void RemoveFailuresOfUnregisteredAddresses(IReadOnlySet<EndpointAddress> registeredAddresses)
   {
      foreach(var address in _failures.Keys.Where(it => !registeredAddresses.Contains(it)).ToList())
      {
         _failureReporter.Reset(address);
         UpdateFailures(failures => failures.Remove(address));
      }
   }

   void UpdateFailures(Action<Dictionary<EndpointAddress, PeerExchangeFailedException>> update)
   {
      var updated = new Dictionary<EndpointAddress, PeerExchangeFailedException>(_failures);
      update(updated);
      Volatile.Write(ref _failures, updated);
   }
}
