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

///<summary>The router of a <see cref="TypermediaClient"/>. It finds endpoints, routes to them and waits for them with the code of an endpoint's router<br/>
/// (<see cref="TypermediaRouter{TConnection}"/>), and delivers nothing: connecting to an endpoint is no more than knowing what it serves, and where.</summary>
sealed class TypermediaClientRouter : TypermediaRouter<EndpointConnection>
{
   readonly ITypeMap _typeMap;
   readonly RetryingEndpointRegistry _registry;
   readonly KnownPeerMap _knownEndpoints = new();

   ///<summary>What ended the discovery loop, if anything did but the client's disposal: a failure in Compze's own code, which waiting doesn't mend.</summary>
   Exception? _discoveryFailure;

   internal TypermediaClientRouter(IEndpointRegistry registry, ITypeMap typeMap, IEndpointInformationQueryTransport endpointInformationQueryTransport, TimeProvider clock)
      : base(typeMap, endpointInformationQueryTransport, clock, ConnectionLog.OfClient)
   {
      _typeMap = typeMap;
      _registry = new RetryingEndpointRegistry(registry);
   }

   ///<summary>Starts to find endpoints, and returns at once. A call waits for the endpoint that it goes to.</summary>
   internal void Start() => CreateDiscovery(_registry, ignoredAddresses: new HashSet<EndpointAddress>()).Start(OnConnectedToRegisteredEndpoints, OnDiscoveryFailed);

   void OnDiscoveryFailed(Exception failure)
   {
      this.Log().Critical(failure, "A typermedia client can't find endpoints any more. Every call it makes from now on fails.");
      Monitor.Update(() => _discoveryFailure = failure);
   }

   public override Exception? RegistryFailure => _registry.Failure;

   public override IReadOnlyList<EndpointId> GetKnownHandlerIds(Type tessageType) => _knownEndpoints.GetHandlerIds(tessageType);

   private protected override Task ConnectAsync(EndpointDiscovery.Answer answer, EndpointConnection? installedAtAddress, CancellationToken cancellationToken)
   {
      _knownEndpoints.AddOrUpdate(new KnownPeer(answer.Endpoint.Id, answer.Endpoint.HandledTessageTypes, _typeMap));
      Monitor.Update(() =>
      {
         if(IsStopped) return;
         if(installedAtAddress != null) RemoveConnection(installedAtAddress);
         if(Connections.TryGetValue(answer.Endpoint.Id, out var previous)) RemoveConnection(previous);
         AddConnection(new EndpointConnection(answer.Address, answer.Endpoint));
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

   private protected override string ClosedDescription => "The client has been disposed, so it sends no tuery or typermedia tommand any more.";

   private protected override void AssertDiscoversEndpoints()
   {
      if(_discoveryFailure != null) throw new TessageNotExecutedException($"The client can't find endpoints any more: {_discoveryFailure.Message}", _discoveryFailure);
   }

   ///<summary>Ends every wait for an endpoint at once, then the discovery.</summary>
   public override async ValueTask DisposeAsync()
   {
      OnStopRequested();
      Stop();
      await base.DisposeAsync().caf();
      CloseTypermediaRoutes();
   }
}
