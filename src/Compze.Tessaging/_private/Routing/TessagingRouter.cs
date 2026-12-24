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

///<summary>An endpoint's router. To the routes of a <see cref="TypermediaRouter{TConnection}"/> it adds delivery: each connection has the streams that deliver best-effort<br/>
/// tevents, and what the outbox holds for the endpoint, in an exactly-once endpoint.</summary>
///<remarks>How installing and dropping connections keeps delivery exactly-once and in order is walked through in<br/>
/// <c>src/Compze.Tessaging/dev_docs/how-endpoints-are-discovered.md</c>.</remarks>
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
   //Null when the endpoint wires no outbox — the guarantee-free distributed composition: its connections then carry no exactly-once delivery stream.
   readonly TessagingConnection.ExactlyOnceDeliveryStream.Factory? _exactlyOnceStreamFactory;
   readonly IPeerRegistry _peerRegistry;
   readonly EndpointConfiguration _configuration;
   readonly EndpointInstance _instance;
   readonly ITaskRunner _taskRunner;
   readonly FatalFailures _fatalFailures;

   readonly Dictionary<Type, TessagingConnection> _tommandHandlerRoutes = [];
   EndpointAddressAnnouncement? _ownAnnouncement;

   bool _deliveryStarted;
   bool _disposed;

   TessagingRouter(ITessagesInFlightTracker tessagesInFlightTracker, ITypeMap typeMap,
                   ITransportMessagePoster transportMessagePoster, IEndpointInformationQueryTransport endpointDiscoveryQueryTransport,
                   TessagingConnection.BestEffortDeliveryStream.Factory bestEffortStreamFactory,
                   IEnumerable<TessagingConnection.ExactlyOnceDeliveryStream.Factory> exactlyOnceStreamFactory,
                   IPeerRegistry peerRegistry, EndpointConfiguration configuration, EndpointInstance instance,
                   ITaskRunner taskRunner, FatalFailures fatalFailures, TimeProvider clock) : base(typeMap, endpointDiscoveryQueryTransport, clock, ConnectionLog.OfEndpoint)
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
      //With no registry declared there is no membership to converge on: the endpoint connects to no other endpoint.
      if(endpointRegistry is null) return;

      //Routes lead only to other endpoints. Nothing self-addressed ever crosses the wire: the handler map serves local tommands inline, the endpoint's own
      //tevent subscriptions by in-boundary participation (the consistency law), and the typermedia it serves itself through the typermedia loopback.
      var discovery = CreateDiscovery(endpointRegistry, ignoredAddresses: new HashSet<EndpointAddress> { ownAddress });
      await discovery.ConnectToRegisteredEndpointsAsync(cancellationToken).caf();
      OnConnectedToRegisteredEndpoints();
      cancellationToken.ThrowIfCancellationRequested();
      discovery.StartLoop(onFailed: _fatalFailures.Report);
   }

   ///<summary>None: an endpoint whose registry can't be read stops, since that is a fatal failure.</summary>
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

      //Awaited outside the monitor, so the router's lookups don't wait for the send loops to wind down, and no thread is held
      //while they do. Awaited before the reconciliation pass connects anyone, so a connection to the same endpoint made by a
      //later pass never delivers while this one's loops still run.
      await connection.RetireAsync(_fatalFailures).caf();
   }

   private protected override async Task ConnectAsync(EndpointDiscovery.Answer answer, TessagingConnection? installedAtAddress, CancellationToken cancellationToken)
   {
      //Another instance of this endpoint is never a peer: it is never connected to, nor recorded in the peer registry.
      if(answer.Endpoint.Id == _instance.Endpoint)
      {
         HandleInstanceConflict(answer.Endpoint.Instance, answer.Address);
         return;
      }

#pragma warning disable CA2000//We are passing this disposable into a collection that we track disposal for
      var connection = new TessagingConnection(_tessagesInFlightTracker, answer.Address, answer.Endpoint, _transportMessagePoster, _endpointDiscoveryQueryTransport, _bestEffortStreamFactory, _exactlyOnceStreamFactory, _taskRunner);
#pragma warning restore CA2000

      //Each answer updates the known peers: first contact creates the peer, a later one replaces its stored
      //advertisement (see src/Compze.Tessaging/dev_docs/peers.md).
      try
      {
         connection.StartInstallation(); //Before the recording, from which what this endpoint publishes fans out to the peer.
         await _peerRegistry.RecordAdvertisementAsync(connection.EndpointInformation, cancellationToken).caf();
         if(installedAtAddress != null) await DropConnectionAsync(installedAtAddress).caf();

         //Only the discovery loop installs connections, one at a time. A restart can advertise the same
         //endpoint id at a different address. Join and unregister its old streams before starting the new backlog.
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

      //Publish the route and start delivery in one update. Numbering enqueues on the new stream every row numbered
      //after registration. Its backlog includes rows numbered while there was no stream for this receiver.
      AddConnection(connection);
      if(_deliveryStarted) connection.StartDelivery();
      return true;
   }

   ///<summary>Decides what this endpoint does on discovering <paramref name="other"/>, another instance of itself, at<br/>
   /// <paramref name="address"/>: the registry lists it, so they overlap, as in a handover to a new process. The older of a<br/>
   /// best-effort endpoint's two instances stops, and the newer runs on, announcing its address again so that a registry that<br/>
   /// lists one address for an endpoint lists the newer one, where the older one then discovers it. Both instances decide by the<br/>
   /// same order (<see cref="EndpointInstance.IsNewerThan"/>), so never both stop, nor both run on.</summary>
   ///<remarks>The order is that of when each instance started, by the clock of its own machine. When the two clocks differ by<br/>
   /// more than the time between the two starts, or one machine's clock was set back by more than that between them, the<br/>
   /// instance that actually started last is the one that stops. It says so, naming the other, and subscribers order the two<br/>
   /// instances' tevents by the same order, so none are handled out of order: see<br/>
   /// <c>src/Compze.Tessaging/dev_docs/when-two-instances-of-an-endpoint-discover-each-other.md</c>.</remarks>
   ///<remarks>An exactly-once endpoint runs in exactly one process at a time: its process lock rejects a second instance at<br/>
   /// its start. Discovering another instance means the two store their state in different domain databases, a misconfiguration,<br/>
   /// and whichever instance discovers the other stops.</remarks>
   void HandleInstanceConflict(EndpointInstance other, EndpointAddress address)
   {
      State.Assert(other != _instance, $"Endpoint '{_configuration.Name}' ({_configuration.Id}) connected to itself at {address.Uri}: the address it announced is not the address its transport server listens at.");
      State.Assert(!HasExactlyOnceDelivery,
                   $"The endpoint at {address.Uri} responded to discovery with this endpoint's own identity ({_configuration.Id}): another process is running under this endpoint's EndpointId, and an endpoint runs in exactly one process at a time.");
      if(other.IsNewerThan(_instance)) throw new EndpointInstanceSupersededException(_configuration, _instance, other, address);

      this.Log().Info($"Endpoint '{_configuration.Name}' ({_configuration.Id}) discovered an older instance of itself, {other.Id}, at {address.Uri}, and announces its own address again, so that the older instance discovers this one and stops.");
      _ownAnnouncement!.ReannounceIfActive();
   }

   ///<summary>Whether this endpoint delivers exactly-once: it has an outbox, and so the exactly-once delivery streams.</summary>
   bool HasExactlyOnceDelivery => _exactlyOnceStreamFactory != null;

   public void StartDelivery() => Monitor.Update(() =>
   {
      _deliveryStarted = true;
      foreach(var connection in Connections.Values)
         connection.StartDelivery();
   });

   public async Task StopDeliveryAsync(Action<string> reportStopPhase)
   {
      //Join the discovery loop before returning: a pass in flight holds the peer-registry advertisement transaction open
      //(ConnectAsync -> RecordAdvertisementAsync), so stopping delivery must mean that transaction
      //has reached its terminal state - not merely that the loop was signalled. Awaited outside the monitor: a pass in flight
      //takes the monitor to finish, so joining while holding it would deadlock. Ordered before the connections are stopped so
      //their delivery threads are no longer blocked behind that transaction's locks when they are joined.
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
      //Awaited outside the monitor, so the router's lookups don't wait for the send loops to wind down, and no thread is held
      //while they do.
      reportStopPhase("waiting for outgoing delivery streams to finish");
      await Task.WhenAll(stoppingConnections.Select(connection => connection.AwaitDeliveryStoppedAsync())).caf();
   }

   private protected override void RegisterDeliveryRoutes(TessagingConnection connection, ResolvedAdvertisement advertisement) =>
      advertisement.DurableTommands.ForEach(tommandType => _tommandHandlerRoutes.Add(tommandType, connection));

   private protected override void ClearDeliveryRoutes() => _tommandHandlerRoutes.Clear();

   public ITessagingInboxConnection? FindLiveHandlerConnection(Type tommandType) => Monitor.Read(() => _tommandHandlerRoutes.GetValueOrDefault(tommandType));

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
