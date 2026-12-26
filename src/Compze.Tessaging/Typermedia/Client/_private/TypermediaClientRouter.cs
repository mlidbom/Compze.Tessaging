using Compze.Internals.Logging;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Peers;
using Compze.Tessaging.Peers._private;
using Compze.Threading.Tasks;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging.Typermedia.Client._private;

sealed class TypermediaClientRouter : TypermediaRouter<EndpointConnection>
{
   readonly ITypeMap _typeMap;
   readonly RetryingEndpointRegistry _registry;
   readonly KnownPeerMap _knownEndpoints = new();

   Exception? _discoveryFailure;

   internal TypermediaClientRouter(IEndpointRegistry registry, ITypeMap typeMap, IEndpointInformationQueryTransport endpointInformationQueryTransport, TimeProvider clock)
      : base(typeMap, endpointInformationQueryTransport, clock, ConnectionLog.ForClient)
   {
      _typeMap = typeMap;
      _registry = new RetryingEndpointRegistry(registry);
   }

   internal void Start() => CreateDiscovery(_registry, ignoredAddresses: new HashSet<EndpointAddress>()).Start(OnConnectedToRegisteredEndpoints, OnDiscoveryFailed);

   void OnDiscoveryFailed(Exception failure)
   {
      this.Log().Critical(failure, "A typermedia client can no longer discover endpoints. All its calls fail from now on.");
      Monitor.Update(() => _discoveryFailure = failure);
   }

   public override Exception? RegistryFailure => _registry.Failure;

   public override IReadOnlyList<EndpointId> GetKnownHandlerIds(Type tessageType) => _knownEndpoints.GetHandlerIds(tessageType);

   private protected override Task ConnectAsync(EndpointDiscovery.QueryResult queryResult, EndpointConnection? connectionAtAddress, CancellationToken cancellationToken)
   {
      _knownEndpoints.AddOrUpdate(new KnownPeer(queryResult.Endpoint.Id, queryResult.Endpoint.HandledTessageTypes, _typeMap));
      Monitor.Update(() =>
      {
         if(IsStopped) return;
         if(connectionAtAddress != null) RemoveConnection(connectionAtAddress);
         if(Connections.TryGetValue(queryResult.Endpoint.Id, out var previous)) RemoveConnection(previous);
         AddConnection(new EndpointConnection(queryResult.Address, queryResult.Endpoint));
      });
      return Task.CompletedTask;
   }

   private protected override Task DropConnectionAsync(EndpointConnection connection)
   {
      Monitor.Update(() =>
      {
         if(IsInstalled(connection)) RemoveConnection(connection);
      });
      return Task.CompletedTask;
   }

   private protected override string ClosedDescription => "The client has been disposed, so it can no longer send tueries or typermedia tommands.";

   private protected override void AssertDiscoversEndpoints()
   {
      if(_discoveryFailure != null) throw new TessageNotExecutedException($"The client can no longer discover endpoints: {_discoveryFailure.Message}", _discoveryFailure);
   }

   public override async ValueTask DisposeAsync()
   {
      OnStopRequested();
      Stop();
      await base.DisposeAsync().caf();
      CloseTypermediaRoutes();
   }
}
