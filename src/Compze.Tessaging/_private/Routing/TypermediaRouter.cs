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

///<summary>Routes tueries and typermedia tommands to the endpoints that an <see cref="EndpointDiscovery"/> finds, over one <typeparamref name="TConnection"/> for<br/>
/// each. It is all that a <see cref="Typermedia.Client.TypermediaClient"/> routes, and an endpoint's <see cref="TessagingRouter"/> adds the delivery of tevents and<br/>
/// exactly-once tommands. So a navigator behaves the same in both.</summary>
abstract class TypermediaRouter<TConnection> : ITypermediaRouter, IDiscoveredEndpoints, IAsyncDisposable where TConnection : EndpointConnection
{
   readonly ITypeMap _typeMap;
   readonly IEndpointInformationQueryTransport _endpointInformationQueryTransport;
   readonly TimeProvider _clock;
   readonly ConnectionLog _log;

   //Multi-entry, deliberately: several live endpoints advertising one typermedia type is a diagnosable send-time condition
   //(MultipleHandlersForTypermediaTypeException), never a rebuild failure and never a silent pick.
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

   ///<summary>Guards the router's state. Awaitable: releasing an update lock wakes every condition wait (<see cref="TryAwaitRoutingConditionAsync"/>), so<br/>
   /// state mutations take Update and lookups take Read. On this monitor both are exclusive, and only the wake on release differs.</summary>
   private protected IAwaitableMonitor Monitor { get; }

   ///<summary>The connected endpoints. To be used while holding <see cref="Monitor"/>.</summary>
   private protected IReadOnlyDictionary<EndpointId, TConnection> Connections => _connections;
   readonly Dictionary<EndpointId, TConnection> _connections = [];

   ///<summary>Whether the router has stopped connecting to endpoints and dropping them.</summary>
   private protected bool IsStopped { get; private set; }

   ///<summary>Finds the endpoints. Null until <see cref="CreateDiscovery"/> has been called.</summary>
   private protected EndpointDiscovery? Discovery => _discovery;
   EndpointDiscovery? _discovery;

   private protected EndpointDiscovery CreateDiscovery(IEndpointRegistry registry, IReadOnlySet<EndpointAddress> ignoredAddresses) =>
      _discovery = new EndpointDiscovery(registry, ignoredAddresses, _endpointInformationQueryTransport, _typeMap, this, _clock, _log);

   ///<summary>Records it in an update, which wakes the calls whose handler-availability timeout counts from now on.</summary>
   private protected void OnConnectedToRegisteredEndpoints() => Monitor.Update(() => Volatile.Write(ref _hasConnectedToRegisteredEndpoints, true));

   public bool HasConnectedToRegisteredEndpoints => Volatile.Read(ref _hasConnectedToRegisteredEndpoints);

   public IReadOnlyDictionary<EndpointAddress, Exception> FailedConnections
   {
      get
      {
         var failures = Monitor.Read(() => _connections.Values.Where(it => it.CallFailure != null).ToDictionary(it => it.RemoteAddress, it => it.CallFailure._assert().NotNull()));
         if(_discovery != null)
            foreach(var (address, failure) in _discovery.FailedConnections) failures[address] = failure; //Discovery has tried the address since the call failed.
         return failures;
      }
   }

   public abstract Exception? RegistryFailure { get; }

   public abstract IReadOnlyList<EndpointId> GetKnownHandlerIds(Type tessageType);

   IReadOnlyList<EndpointAddress> IDiscoveredEndpoints.SelectAddressesToAsk(IReadOnlyList<EndpointAddress> candidates, IReadOnlySet<EndpointAddress> failedAddresses) => Monitor.Read<IReadOnlyList<EndpointAddress>>(() =>
   {
      if(IsStopped) return [];
      var byAddress = _connections.Values.ToDictionary(it => it.RemoteAddress);
      return [..candidates.Where(it => !byAddress.TryGetValue(it, out var connection) || connection.RequiresRediscovery() || failedAddresses.Contains(it))];
   });

   ///<summary>An endpoint whose address left the registry is gone: it has stopped, or crashed and been pruned by liveness. What an exactly-once endpoint's outbox<br/>
   /// has for it stays in storage, and the connection that is made when it returns loads it, in send order.</summary>
   async Task IDiscoveredEndpoints.DropUnregisteredAsync(IReadOnlySet<EndpointAddress> registeredAddresses)
   {
      foreach(var connection in Monitor.Read<IReadOnlyList<TConnection>>(() => IsStopped ? [] : [.._connections.Values.Where(it => !registeredAddresses.Contains(it.RemoteAddress))]))
         await DropConnectionAsync(connection).caf();
   }

   ///<summary>Connects to the process that answered, unless it's connected already: then calls go over its connection again, if it answered there, and nothing<br/>
   /// changes if it answered at another address.</summary>
   ///<remarks>A process can be listed at several addresses, such as by its machine's name and by its IP address. It's connected at one of them for as long as it can be<br/>
   /// reached there. Were it connected at whichever answered last, its connection, and so its streams, would be replaced at each pass.</remarks>
   ///<remarks>The connections are looked up now, not when the process was asked: others may have been installed and dropped since.</remarks>
   async Task IDiscoveredEndpoints.ConnectAsync(EndpointDiscovery.Answer answer, CancellationToken cancellationToken)
   {
      var (isStopped, atAddress, toProcess) = Monitor.Read(() => (IsStopped, _connections.Values.SingleOrDefault(it => it.RemoteAddress == answer.Address), FindConnectionToProcess(answer.Endpoint)));
      if(isStopped) return;

      if(toProcess != null && toProcess == atAddress)
         ResumeCallsOver(toProcess, answer.QuestionNumber);
      else if(toProcess == null || toProcess.CouldNotReachProcess)
         await ConnectAsync(answer, atAddress, cancellationToken).caf();
      else if(atAddress != null) //Another endpoint's process listened there before.
         await DropConnectionAsync(atAddress).caf();
   }

   TConnection? FindConnectionToProcess(EndpointInformation process) =>
      _connections.GetValueOrDefault(process.Id) is {} connection && connection.EndpointInformation.HasSameAdvertisedIdentityAs(process) ? connection : null;

   ///<summary>Connects to the endpoint that <paramref name="answer"/> tells of, in place of <paramref name="installedAtAddress"/>, the connection to an earlier process<br/>
   /// at the same address, if there is one, and of any connection to the same endpoint at another address.</summary>
   private protected abstract Task ConnectAsync(EndpointDiscovery.Answer answer, TConnection? installedAtAddress, CancellationToken cancellationToken);

   ///<summary>Drops <paramref name="connection"/>, unless another has already replaced it.</summary>
   private protected abstract Task DropConnectionAsync(TConnection connection);

   ///<summary>Adds <paramref name="connection"/>, and routes to it what its endpoint advertises. To be called while updating <see cref="Monitor"/>.</summary>
   private protected void AddConnection(TConnection connection)
   {
      _connections.Add(connection.EndpointInformation.Id, connection);
      RegisterRoutes(connection);
   }

   private protected bool IsInstalled(TConnection connection) => _connections.GetValueOrDefault(connection.EndpointInformation.Id) == connection;

   ///<summary>Removes <paramref name="connection"/>, and rebuilds the routes from those that remain, since none derived from it must survive. To be called<br/>
   /// while updating <see cref="Monitor"/>.</summary>
   private protected void RemoveConnection(TConnection connection)
   {
      _connections.Remove(connection.EndpointInformation.Id);
      _typermediaHandlerRoutes.Clear();
      ClearDeliveryRoutes();
      foreach(var remaining in _connections.Values) RegisterRoutes(remaining);
   }

   ///<summary>Builds a route for every type of <paramref name="connection"/>'s advertisement that this process maps: an<br/>
   /// advertised type no route serves would be a silently dead subscription, so anything unroutable is asserted against<br/>
   /// (<see cref="ResolvedAdvertisement"/>), and what this process doesn't map can match nothing it sends or publishes. The<br/>
   /// advertising endpoint's <see cref="Engine.HandlerRegistration.TessageHandlerMap"/> asserts the same soundness when its advertisement is first<br/>
   /// computed, where a violation fails loudest.</summary>
   void RegisterRoutes(TConnection connection)
   {
      var advertisement = new ResolvedAdvertisement(connection.EndpointInformation, _typeMap);
      advertisement.TypermediaTommands.Concat(advertisement.Tueries).ForEach(typermediaType => _typermediaHandlerRoutes.GetOrAdd(typermediaType, () => []).Add(connection));
      RegisterDeliveryRoutes(connection, advertisement);
   }

   ///<summary>Registers the routes that delivery takes over <paramref name="connection"/>, for a router that delivers.</summary>
   private protected virtual void RegisterDeliveryRoutes(TConnection connection, ResolvedAdvertisement advertisement) {}

   private protected virtual void ClearDeliveryRoutes() {}

   //Update, not Read, deliberately: waiters must wake to observe that the stop has been requested, and end their waits.
   public void OnStopRequested() => Monitor.Update(() => _stopRequested = true);

   public bool IsStopRequested => Monitor.Read(() => _stopRequested || IsStopped);

   public void Stop() => Monitor.Update(() => IsStopped = true);

   public void CloseTypermediaRoutes() => Monitor.Update(() => _typermediaRoutesClosed = true);

   public Exception? FindReasonForNoCalls(EndpointId endpointId) => Monitor.Read(() =>
      _connections.GetValueOrDefault(endpointId) is {} connection
         ? _discovery?.FailedConnections.GetValueOrDefault(connection.RemoteAddress) ?? connection.ReasonForNoCalls //Discovery has tried the address since a call failed.
         : null);

   public void CloseTypermediaRoute(TypermediaRoute route, PeerExchangeFailedException rejection)
   {
      if(EndCallsOver(route.Connection, it => it.CloseForCalls(rejection)))
         _log.Report(this.Log(), $"Endpoint {route.HandlerEndpointId} at {route.Address.Uri} rejected a call because it is stopping. Calls to it wait for its next process from now on.");
   }

   public void SuspendTypermediaRoute(TypermediaRoute route, PeerExchangeFailedException failure)
   {
      if(EndCallsOver(route.Connection, it => it.SuspendCalls(_discovery._assert().NotNull().LastQuestionNumber, failure)))
         _log.ReportFailure(this.Log(), failure, $"A call could not reach endpoint {route.HandlerEndpointId} at {route.Address.Uri}. Calls to it wait, from now on, for its next process, or for this one to be reachable again.");
   }

   ///<summary>Runs <paramref name="end"/>, which ends the calls over <paramref name="connection"/>. Returns whether the connection was open for calls.</summary>
   bool EndCallsOver(EndpointConnection connection, Action<EndpointConnection> end) => Monitor.Update(() =>
   {
      var wasOpen = connection.IsOpenForCalls;
      end(connection);
      return wasOpen;
   });

   ///<summary>Has calls go over <paramref name="connection"/> again if a call couldn't reach its endpoint: the same process has now responded to<br/>
   /// discovery, to a question asked since then. One that has rejected a call because it is stopping gets no calls again.</summary>
   void ResumeCallsOver(EndpointConnection connection, long answeredQuestion)
   {
      if(Monitor.Read(() => connection.IsOpenForCalls)) return;
      var resumed = Monitor.Update(() =>
      {
         connection.ResumeCalls(answeredQuestion);
         return connection.IsOpenForCalls;
      });
      if(resumed) _log.Report(this.Log(), $"Endpoint {connection.EndpointInformation.Id} at {connection.RemoteAddress.Uri} can be reached again, and gets calls again.");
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

   ///<summary>What a call is told once <see cref="CloseTypermediaRoutes"/> has been called.</summary>
   private protected abstract string ClosedDescription { get; }

   ///<summary>Asserts that the router has a registry to find endpoints through, and hasn't failed to.</summary>
   private protected abstract void AssertDiscoversEndpoints();

   //The condition may call this router's own lookups: the monitor is reentrant, and the condition always runs on the thread
   //holding the monitor's lock - whichever thread the wait resumes on - so the nested lock acquisitions are balanced re-entries,
   //never contention.
   public async Task<bool> TryAwaitRoutingConditionAsync(Func<bool> condition, WaitTimeout timeout, CancellationToken cancellationToken = default) =>
      await Monitor.TryAwaitAsync(condition, cancellationToken, waitTimeout: timeout).caf();

   public bool TryAwaitRoutingCondition(Func<bool> condition, WaitTimeout timeout, CancellationToken cancellationToken = default) =>
      Monitor.TryAwait(condition, cancellationToken, waitTimeout: timeout);

   ///<summary>Ends the discovery, and waits for any connection that it is installing or dropping.</summary>
   public virtual async ValueTask DisposeAsync()
   {
      if(_discovery is not null) await _discovery.DisposeAsync().caf();
   }
}
