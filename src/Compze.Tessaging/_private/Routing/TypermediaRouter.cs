using Compze.Internals.Contracts;
using Compze.Internals.Logging;
using Compze.SystemBX.CollectionsBX.GenericBX;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Threading;
using Compze.Threading.Tasks;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._private.Routing;

abstract class TypermediaRouter<TConnection> : ITypermediaRouter, IDiscoveredEndpoints, IAsyncDisposable where TConnection : EndpointConnection
{
   readonly ITypeMap _typeMap;
   readonly IEndpointInformationQueryTransport _endpointInformationQueryTransport;
   readonly TimeProvider _clock;
   readonly ConnectionLog _log;

   //Each type has a list, because several live endpoints may advertise the same typermedia type. That must not prevent the routes
   //from being rebuilt, and no endpoint may be picked silently. It is reported when a tessage is sent
   //(MultipleHandlersForTypermediaTypeException).
   readonly Dictionary<Type, List<TConnection>> _typermediaHandlerRoutes = [];
   bool _hasConnectedToRegisteredEndpoints;
   bool _stopRequested;
   bool _typermediaRoutesClosed;

   private protected TypermediaRouter(ITypeMap typeMap, IEndpointInformationQueryTransport endpointInformationQueryTransport, TimeProvider clock, ConnectionLog log)
   {
      _typeMap = typeMap;
      _endpointInformationQueryTransport = endpointInformationQueryTransport;
      _clock = clock;
      _log = log;
      Monitor = IAwaitableMonitor.New(clock);
   }

   private protected IAwaitableMonitor Monitor { get; }

   private protected IReadOnlyDictionary<EndpointId, TConnection> Connections => _connections;
   readonly Dictionary<EndpointId, TConnection> _connections = [];

   private protected bool IsStopped { get; private set; }

   private protected EndpointDiscovery? Discovery => _discovery;
   EndpointDiscovery? _discovery;

   private protected EndpointDiscovery CreateDiscovery(IEndpointRegistry registry, IReadOnlySet<EndpointAddress> ignoredAddresses) =>
      _discovery = new EndpointDiscovery(registry, ignoredAddresses, _endpointInformationQueryTransport, _typeMap, this, _clock, _log);

   private protected void OnConnectedToRegisteredEndpoints() => Monitor.Update(() => Volatile.Write(ref _hasConnectedToRegisteredEndpoints, true));

   public bool HasConnectedToRegisteredEndpoints => Volatile.Read(ref _hasConnectedToRegisteredEndpoints);

   public IReadOnlyDictionary<EndpointAddress, Exception> FailedConnections
   {
      get
      {
         var failures = Monitor.Read(() => _connections.Values.Where(it => it.CallFailure != null).ToDictionary(it => it.RemoteAddress, it => it.CallFailure._assert().NotNull()));
         if(_discovery != null)
            foreach(var (address, failure) in _discovery.FailedConnections) failures[address] = failure; //Discovery has queried the address since the call failed, so its failure is newer.
         return failures;
      }
   }

   public abstract Exception? RegistryFailure { get; }

   public abstract IReadOnlyList<EndpointId> GetKnownHandlerIds(Type tessageType);

   IReadOnlyList<EndpointAddress> IDiscoveredEndpoints.SelectAddressesToQuery(IReadOnlyList<EndpointAddress> candidates, IReadOnlySet<EndpointAddress> failedAddresses) => Monitor.Read<IReadOnlyList<EndpointAddress>>(() =>
   {
      if(IsStopped) return [];
      var connectionsByAddress = _connections.Values.ToDictionary(it => it.RemoteAddress);
      return [..candidates.Where(it => !connectionsByAddress.TryGetValue(it, out var connection) || connection.RequiresRediscovery() || failedAddresses.Contains(it))];
   });

   async Task IDiscoveredEndpoints.DropUnregisteredAsync(IReadOnlySet<EndpointAddress> registeredAddresses)
   {
      foreach(var connection in Monitor.Read<IReadOnlyList<TConnection>>(() => IsStopped ? [] : [.._connections.Values.Where(it => !registeredAddresses.Contains(it.RemoteAddress))]))
         await DropConnectionAsync(connection).caf();
   }

   async Task IDiscoveredEndpoints.ConnectAsync(EndpointDiscovery.QueryResult queryResult, CancellationToken cancellationToken)
   {
      var (isStopped, connectionAtAddress, connectionToProcess) = Monitor.Read(() => (IsStopped, _connections.Values.SingleOrDefault(it => it.RemoteAddress == queryResult.Address), FindConnectionToProcess(queryResult.Endpoint)));
      if(isStopped) return;

      if(connectionToProcess != null && connectionToProcess == connectionAtAddress)
         ResumeCalls(connectionToProcess, queryResult.QueryNumber);
      else if(connectionToProcess == null || connectionToProcess.HasFailedToReachProcess)
         await ConnectAsync(queryResult, connectionAtAddress, cancellationToken).caf();
      else if(connectionAtAddress != null) //Previously, the process of another endpoint listened at this address.
         await DropConnectionAsync(connectionAtAddress).caf();
   }

   TConnection? FindConnectionToProcess(EndpointInformation process) =>
      _connections.GetValueOrDefault(process.Id) is {} connection && connection.EndpointInformation.HasSameAdvertisedIdentityAs(process) ? connection : null;

   private protected abstract Task ConnectAsync(EndpointDiscovery.QueryResult queryResult, TConnection? connectionAtAddress, CancellationToken cancellationToken);

   private protected abstract Task DropConnectionAsync(TConnection connection);

   ///<summary>Must be called within an update of <see cref="Monitor"/>.</summary>
   private protected void AddConnection(TConnection connection)
   {
      _connections.Add(connection.EndpointInformation.Id, connection);
      RegisterRoutes(connection);
   }

   private protected bool IsInstalled(TConnection connection) => _connections.GetValueOrDefault(connection.EndpointInformation.Id) == connection;

   ///<summary>Must be called within an update of <see cref="Monitor"/>.</summary>
   private protected void RemoveConnection(TConnection connection)
   {
      _connections.Remove(connection.EndpointInformation.Id);
      _typermediaHandlerRoutes.Clear();
      ClearDeliveryRoutes();
      foreach(var remaining in _connections.Values) RegisterRoutes(remaining);
   }

   void RegisterRoutes(TConnection connection)
   {
      var advertisement = new ResolvedAdvertisement(connection.EndpointInformation, _typeMap);
      advertisement.TypermediaTommands.Concat(advertisement.Tueries).ForEach(typermediaType => _typermediaHandlerRoutes.GetOrAdd(typermediaType, () => []).Add(connection));
      RegisterDeliveryRoutes(connection, advertisement);
   }

   private protected virtual void RegisterDeliveryRoutes(TConnection connection, ResolvedAdvertisement advertisement) {}

   private protected virtual void ClearDeliveryRoutes() {}

   //Update, not Read, deliberately: waiters must wake to observe that the stop has been requested, and end their waits.
   public void OnStopRequested() => Monitor.Update(() => _stopRequested = true);

   public bool IsStopRequested => Monitor.Read(() => _stopRequested || IsStopped);

   public void Stop() => Monitor.Update(() => IsStopped = true);

   public void CloseTypermediaRoutes() => Monitor.Update(() => _typermediaRoutesClosed = true);

   public Exception? FindCallBlockingFailure(EndpointId endpointId) => Monitor.Read(() =>
      _connections.GetValueOrDefault(endpointId) is {} connection
         ? _discovery?.FailedConnections.GetValueOrDefault(connection.RemoteAddress) ?? connection.CallBlockingFailure //Discovery has queried the address since the call failed, so its failure is newer.
         : null);

   public void CloseTypermediaRoute(TypermediaRoute route, PeerExchangeFailedException rejection)
   {
      if(StopCalls(route.Connection, it => it.CloseForCalls(rejection)))
         _log.Report(this.Log(), $"Endpoint {route.HandlerEndpointId} at {route.Address.Uri} rejected a call because it is stopping. Calls to it wait for its next process from now on.");
   }

   public void SuspendTypermediaRoute(TypermediaRoute route, PeerExchangeFailedException failure)
   {
      if(StopCalls(route.Connection, it => it.SuspendCalls(_discovery._assert().NotNull().LastQueryNumber, failure)))
         _log.ReportFailure(this.Log(), failure, $"A call could not reach endpoint {route.HandlerEndpointId} at {route.Address.Uri}. From now on, calls to it wait until its next process has started, or until this one can be reached again.");
   }

   bool StopCalls(EndpointConnection connection, Action<EndpointConnection> stop) => Monitor.Update(() =>
   {
      var wasOpen = connection.IsOpenForCalls;
      stop(connection);
      return wasOpen;
   });

   void ResumeCalls(EndpointConnection connection, long answeredQueryNumber)
   {
      if(Monitor.Read(() => connection.IsOpenForCalls)) return;
      var resumed = Monitor.Update(() =>
      {
         connection.ResumeCalls(answeredQueryNumber);
         return connection.IsOpenForCalls;
      });
      if(resumed) _log.Report(this.Log(), $"Endpoint {connection.EndpointInformation.Id} at {connection.RemoteAddress.Uri} can be reached again. Calls to it no longer wait.");
   }

   public bool HasLiveConnectionTo(EndpointId endpointId) => Monitor.Read(() => _connections.TryGetValue(endpointId, out var connection) && connection.IsOpenForCalls);

   public IReadOnlyList<TypermediaRoute> GetTypermediaRoutes(Type tessageType) =>
      Monitor.Read(() =>
      {
         State.Assert(!_typermediaRoutesClosed, () => ClosedDescription);
         AssertDiscoversEndpoints();
         return _typermediaHandlerRoutes.TryGetValue(tessageType, out var connections)
                   ? (IReadOnlyList<TypermediaRoute>)[..connections.Where(connection => connection.IsOpenForCalls).Select(connection => new TypermediaRoute(connection))]
                   : [];
      });

   private protected abstract string ClosedDescription { get; }

   private protected abstract void AssertDiscoversEndpoints();

   //The condition may call this router's own lookups, which take the monitor's lock again. They never block: the monitor is
   //reentrant, and whichever thread the wait resumes on, the condition runs on the thread that holds the lock.
   public async Task<bool> TryAwaitRoutingConditionAsync(Func<bool> condition, WaitTimeout timeout, CancellationToken cancellationToken = default) =>
      await Monitor.TryAwaitAsync(condition, cancellationToken, waitTimeout: timeout).caf();

   public bool TryAwaitRoutingCondition(Func<bool> condition, WaitTimeout timeout, CancellationToken cancellationToken = default) =>
      Monitor.TryAwait(condition, cancellationToken, waitTimeout: timeout);

   public virtual async ValueTask DisposeAsync()
   {
      if(_discovery is not null) await _discovery.DisposeAsync().caf();
   }
}
