using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.SystemBX.CollectionsBX.GenericBX;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.Discovery._private;
using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging.Peers._internal;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Threading;
using Compze.Threading.Tasks;
using Compze.TypeIdentifiers;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;

namespace Compze.Tessaging._private.Routing;

static class TessagingTransportRegistrar
{
   internal static IComponentRegistrar TessagingTransport(this IComponentRegistrar registrar)
      => registrar.Register(TessagingRouter.RegisterWith)
                  .Register(ReceivedTessageTypes.RegisterWith);
}

class TessagingRouter : TypermediaRouter<TessagingConnection>, ITessagingRouter
{
   public static void RegisterWith(IComponentRegistrar registrar)
      => registrar.Register(Singleton.For<ITessagingRouter>().CreatedBy(
            (ITessagesInFlightTracker tessagesInFlightTracker, ITypeMap typeMap,
             ITransportMessagePoster transportMessagePoster, IEndpointInformationQueryTransport endpointDiscoveryQueryTransport,
             TessagingConnection.BestEffortDeliveryStream.Factory bestEffortStreamFactory,
             IComponentSet<TessagingConnection.ExactlyOnceDeliveryStream.Factory> exactlyOnceStreamFactory,
             IPeerRegistry peerRegistry, EndpointConfiguration configuration, EndpointInstance instance,
             ITaskRunner taskRunner, FatalFailures fatalFailures, TimeProvider clock)
               => new TessagingRouter(tessagesInFlightTracker, typeMap, transportMessagePoster, endpointDiscoveryQueryTransport,
                                      bestEffortStreamFactory, exactlyOnceStreamFactory, peerRegistry, configuration, instance,
                                      taskRunner, fatalFailures, clock)));

   readonly ITessagesInFlightTracker _tessagesInFlightTracker;
   readonly ITransportMessagePoster _transportMessagePoster;
   readonly IEndpointInformationQueryTransport _endpointDiscoveryQueryTransport;
   readonly TessagingConnection.BestEffortDeliveryStream.Factory _bestEffortStreamFactory;
   //Null when the endpoint has no outbox, that is, for a best-effort endpoint. Its connections then have no exactly-once delivery
   //stream.
   readonly TessagingConnection.ExactlyOnceDeliveryStream.Factory? _exactlyOnceStreamFactory;
   readonly IPeerRegistry _peerRegistry;
   readonly EndpointConfiguration _configuration;
   readonly EndpointInstance _instance;
   readonly ITaskRunner _taskRunner;
   readonly FatalFailures _fatalFailures;

   //Each type has a list, because several connected endpoints may handle the same tommand type. That must not prevent the
   //endpoint from connecting to them, and none of them may be picked silently. It is reported when a tommand is sent
   //(MultipleHandlersForTessageTypeException).
   readonly Dictionary<Type, List<TessagingConnection>> _tommandHandlerRoutes = [];
   EndpointAddressAnnouncement? _ownAnnouncement;

   bool _deliveryStarted;
   bool _disposed;

   TessagingRouter(ITessagesInFlightTracker tessagesInFlightTracker, ITypeMap typeMap,
                   ITransportMessagePoster transportMessagePoster, IEndpointInformationQueryTransport endpointDiscoveryQueryTransport,
                   TessagingConnection.BestEffortDeliveryStream.Factory bestEffortStreamFactory,
                   IEnumerable<TessagingConnection.ExactlyOnceDeliveryStream.Factory> exactlyOnceStreamFactory,
                   IPeerRegistry peerRegistry, EndpointConfiguration configuration, EndpointInstance instance,
                   ITaskRunner taskRunner, FatalFailures fatalFailures, TimeProvider clock) : base(typeMap, endpointDiscoveryQueryTransport, clock, ConnectionLog.ForEndpoint)
   {
      _tessagesInFlightTracker = tessagesInFlightTracker;
      _transportMessagePoster = transportMessagePoster;
      _endpointDiscoveryQueryTransport = endpointDiscoveryQueryTransport;
      _bestEffortStreamFactory = bestEffortStreamFactory;
      _exactlyOnceStreamFactory = exactlyOnceStreamFactory.SingleOrDefault();
      _peerRegistry = peerRegistry;
      _configuration = configuration;
      _instance = instance;
      _taskRunner = taskRunner;
      _fatalFailures = fatalFailures;
   }

   public async Task StartMaintainingConnectionsAsync(IEndpointRegistry? endpointRegistry, EndpointAddress ownAddress, EndpointAddressAnnouncement ownAnnouncement, CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();
      _ownAnnouncement = ownAnnouncement;
      //Without a declared registry, the endpoint connects to no other endpoint.
      if(endpointRegistry is null) return;

      //Routes lead only to other endpoints. What the endpoint sends to itself never passes through the transport. It executes
      //inline the tommands that its handler map contains, runs its own tevent handlers in the publisher's transaction, and passes
      //the typermedia that it serves itself through the typermedia loopback.
      var discovery = CreateDiscovery(endpointRegistry, ignoredAddresses: new HashSet<EndpointAddress> { ownAddress });
      await discovery.ConnectToRegisteredEndpointsAsync(cancellationToken).caf();
      OnConnectedToRegisteredEndpoints();
      cancellationToken.ThrowIfCancellationRequested();
      discovery.StartLoop(onFailed: _fatalFailures.Report);
   }

   public override Exception? RegistryFailure => null;

   public override IReadOnlyList<EndpointId> GetKnownHandlerIds(Type tessageType) => _peerRegistry.GetHandlerIds(tessageType);

   private protected override async Task DropConnectionAsync(TessagingConnection connection)
   {
      var removed = Monitor.Update(() =>
      {
         if(!IsInstalled(connection)) return false;
         connection.RequestDeliveryStop();
         RemoveConnection(connection);
         return true;
      });
      if(!removed) return;

      //Awaited outside the monitor, so that lookups in the router don't wait for the send loops to end, and without blocking a
      //thread. Awaited before the reconciliation pass connects to any endpoint, so that a later connection to the same endpoint
      //never delivers while the loops of this one still run.
      await connection.RetireAsync(_fatalFailures).caf();
   }

   private protected override async Task ConnectAsync(EndpointDiscovery.QueryResult queryResult, TessagingConnection? connectionAtAddress, CancellationToken cancellationToken)
   {
      //Another instance of this endpoint is never a peer: it is never connected to, nor recorded in the peer registry.
      if(queryResult.Endpoint.Id == _instance.Endpoint)
      {
         HandleInstanceConflict(queryResult.Endpoint.Instance, queryResult.Address);
         return;
      }

#pragma warning disable CA2000//We are passing this disposable into a collection that we track disposal for
      var connection = new TessagingConnection(_tessagesInFlightTracker, queryResult.Address, queryResult.Endpoint, _transportMessagePoster, _endpointDiscoveryQueryTransport, _bestEffortStreamFactory, _exactlyOnceStreamFactory, _taskRunner);
#pragma warning restore CA2000

      //Each response updates the known peers. The first creates the peer, and a later one replaces its stored advertisement (see
      //src/Compze.Tessaging/dev_docs/peers.md).
      try
      {
         connection.ReportInstallationStarted(); //Before the advertisement is recorded, because this endpoint's publications are routed to the peer from then on.
         await _peerRegistry.RecordAdvertisementAsync(connection.EndpointInformation, cancellationToken).caf();
         if(connectionAtAddress != null) await DropConnectionAsync(connectionAtAddress).caf();

         //Only the discovery loop installs connections, one at a time. An endpoint that restarts can advertise the same endpoint
         //id at a different address. The streams of its old connection must have ended and been unregistered before the new
         //connection loads its backlog.
         var previous = Monitor.Read(() => Connections.GetValueOrDefault(connection.EndpointInformation.Id));
         if(previous != null) await DropConnectionAsync(previous).caf();
      }
      catch
      {
         //An unrecorded advertisement must not leave a live connection behind.
         await connection.DisposeAsync().caf();
         throw;
      }

      if(!Monitor.Update(() => TryInstall(connection)))
         await connection.DisposeAsync().caf();
   }

   bool TryInstall(TessagingConnection connection)
   {
      if(IsStopped) return false;

      //The route is published and its delivery started in one update. The numbering enqueues on the new stream every row that it
      //numbers after the stream has been registered. The stream's backlog contains the rows that were numbered while there was no
      //stream for this receiver.
      AddConnection(connection);
      if(_deliveryStarted) connection.StartDelivery();
      return true;
   }

   void HandleInstanceConflict(EndpointInstance other, EndpointAddress address)
   {
      State.Assert(other != _instance, $"Endpoint '{_configuration.Name}' ({_configuration.Id}) connected to itself at {address.Uri}: the address it announced is not the address its transport server listens at.");
      State.Assert(!HasExactlyOnceDelivery,
                   $"The endpoint at {address.Uri} responded to discovery with this endpoint's own identity ({_configuration.Id}): another process is running under this endpoint's EndpointId, and an endpoint runs in exactly one process at a time.");
      if(other.IsNewerThan(_instance)) throw new EndpointInstanceSupersededException(_configuration, _instance, other, address);

      this.Log().Info($"Endpoint '{_configuration.Name}' ({_configuration.Id}) discovered an older instance of itself, {other.Id}, at {address.Uri}, and announces its own address again, so that the older instance discovers this one and stops.");
      _ownAnnouncement!.ReannounceIfActive();
   }

   bool HasExactlyOnceDelivery => _exactlyOnceStreamFactory != null;

   public void StartDelivery() => Monitor.Update(() =>
   {
      _deliveryStarted = true;
      foreach(var connection in Connections.Values)
         connection.StartDelivery();
   });

   public async Task StopDeliveryAsync(Action<string> reportStopPhase)
   {
      //Waits until the discovery loop has ended. A pass that is still running holds the transaction open that records the
      //advertisement (ConnectAsync -> RecordAdvertisementAsync). So it is not enough to signal the loop: delivery has stopped
      //only when that transaction has ended. This waits outside the monitor, because the running pass needs the monitor to
      //finish, so the wait would otherwise deadlock. It comes before the connections are stopped, so that their delivery threads
      //are no longer blocked by the transaction's locks when they are awaited.
      reportStopPhase("waiting for connection reconciliation to finish");
      if(Discovery is not null) await Discovery.DisposeAsync().caf();
      reportStopPhase("signalling outgoing delivery streams to stop");
      var stoppingConnections = Monitor.Update(() =>
      {
         _deliveryStarted = false;
         foreach(var connection in Connections.Values)
            connection.RequestDeliveryStop();
         return Connections.Values.ToList();
      });
      //Awaited outside the monitor, so that lookups in the router don't wait for the send loops to end, and without blocking a
      //thread.
      reportStopPhase("waiting for outgoing delivery streams to finish");
      await Task.WhenAll(stoppingConnections.Select(connection => connection.AwaitDeliveryStoppedAsync())).caf();
   }

   private protected override void RegisterDeliveryRoutes(TessagingConnection connection, ResolvedAdvertisement advertisement) =>
      advertisement.DurableTommands.ForEach(tommandType => _tommandHandlerRoutes.GetOrAdd(tommandType, () => []).Add(connection));

   private protected override void ClearDeliveryRoutes() => _tommandHandlerRoutes.Clear();

   public IReadOnlyList<EndpointId> GetConnectedTommandHandlerIds(Type tommandType) => Monitor.Read<IReadOnlyList<EndpointId>>(() =>
      _tommandHandlerRoutes.TryGetValue(tommandType, out var connections) ? [..connections.Select(it => it.EndpointInformation.Id)] : []);

   private protected override string ClosedDescription => "The endpoint has stopped, so it sends no tuery or typermedia tommand to another endpoint any more.";

   private protected override void AssertDiscoversEndpoints() =>
      State.Assert(Discovery is not null,
                   () => "Remote typermedia navigation requires the registry the endpoint discovers other endpoints through — declare DiscoverEndpointsThrough/ParticipateIn on the endpoint's distributed feature.");

   public override async ValueTask DisposeAsync()
   {
      var alreadyDisposed = false;
      Monitor.Update(() =>
      {
         alreadyDisposed = _disposed;
         _disposed = true;
         Stop();
         CloseTypermediaRoutes();
      });
      if(alreadyDisposed) return;

      await base.DisposeAsync().caf();

      var connections = Monitor.Update(() =>
      {
         foreach(var connection in Connections.Values) connection.RequestDeliveryStop();
         return Connections.Values.ToList();
      });
      var failures = new FailureGatherer();
      foreach(var connection in connections)
         await failures.RunAsync(() => connection.DisposeAsync().AsTask()).caf();
      failures.ThrowIfAny("Several outgoing Tessaging connections failed to dispose.");
   }
}
