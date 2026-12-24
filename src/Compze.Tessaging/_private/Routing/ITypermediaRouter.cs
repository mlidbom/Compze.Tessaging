using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Threading;

namespace Compze.Tessaging._private.Routing;

///<summary>Knows the connected endpoints that execute tueries and typermedia tommands: what the navigator of an endpoint and that of a<br/>
/// <see cref="Typermedia.Client.TypermediaClient"/> route through.</summary>
interface ITypermediaRouter
{
   ///<summary>Records that the endpoint's stop, or the client's disposal, has been requested. The router works on, since the stop first waits for work that<br/>
   /// may call other endpoints.</summary>
   void OnStopRequested();

   ///<summary>True once the endpoint's stop, or the client's disposal, has been requested. No call or send then waits any longer for another endpoint to<br/>
   /// connect, since the stop may be waiting for the handler that makes it. Becoming true ends no wait by itself, but has each wait's condition checked<br/>
   /// again, as a route update does.</summary>
   bool IsStopRequested { get; }

   ///<summary>Whether each address that was registered at the start has been connected to, or has failed to be. Only from then on does a call's<br/>
   /// handler-availability timeout count, so that it isn't spent on the first discovery.</summary>
   bool HasConnectedToRegisteredEndpoints { get; }

   ///<summary>Closes the routes that tueries and typermedia tommands take to other endpoints: <see cref="GetTypermediaRoutes"/> throws from now<br/>
   /// on. An endpoint's stop calls it once all the work that it waits for has ended, or has outlived the stop's final join.</summary>
   void CloseTypermediaRoutes();

   ///<summary>Closes <paramref name="route"/>, whose endpoint has rejected a call because it is stopping: <see cref="GetTypermediaRoutes"/> returns no<br/>
   /// route over its connection from now on. The endpoint's next process gets a connection, and so a route, of its own, also when it<br/>
   /// listens at the same address.</summary>
   ///<remarks>It closes the connection for calls only. Exactly-once and best-effort delivery over it have their own handling of an<br/>
   /// endpoint that stops.</remarks>
   ///<param name="route">The route over which the call was sent.</param>
   ///<param name="rejection">What the call failed with.</param>
   void CloseTypermediaRoute(TypermediaRoute route, PeerExchangeFailedException rejection);

   ///<summary>Closes <paramref name="route"/>, whose endpoint a call couldn't reach, as <paramref name="failure"/> says, as<br/>
   /// <see cref="CloseTypermediaRoute"/> does, but only until the router finds that the same process can be reached after all.</summary>
   void SuspendTypermediaRoute(TypermediaRoute route, PeerExchangeFailedException failure);

   ///<summary>Whether a live connection to the endpoint currently exists that is open for calls: the router's definition of the peer being<br/>
   /// up, which the internal specifications observe to script downtime and return deterministically.</summary>
   bool HasLiveConnectionTo(EndpointId endpointId);

   ///<summary>Returns all live routes for <paramref name="tessageType"/> that are neither closed nor suspended (<see cref="CloseTypermediaRoute"/>,<br/>
   /// <see cref="SuspendTypermediaRoute"/>). A send requires a single route. Throws if the endpoint has no discovery registry, or once<br/>
   /// <see cref="CloseTypermediaRoutes"/> has been called.</summary>
   IReadOnlyList<TypermediaRoute> GetTypermediaRoutes(Type tessageType);

   ///<summary>Returns every endpoint discovered so far, connected or not, whose last advertisement handles exactly <paramref name="tessageType"/>.</summary>
   IReadOnlyList<EndpointId> GetKnownHandlerIds(Type tessageType);

   ///<summary>The registered addresses where no process could be reached when that was last tried, by discovery or by a call, each with the reason. The handler that a<br/>
   /// call waits for may be at one of them.</summary>
   IReadOnlyDictionary<EndpointAddress, Exception> FailedConnections { get; }

   ///<summary>Finds why the connected process of <paramref name="endpointId"/> gets no calls, as last found at its address: it rejected a call because it is stopping, a call couldn't<br/>
   /// reach it, or discovery found none there since, or one of another protocol version. Null when it gets calls, or none is connected.</summary>
   Exception? FindReasonForNoCalls(EndpointId endpointId);

   ///<summary>Why the registry can't be read at present. Null when it can.</summary>
   Exception? RegistryFailure { get; }

   ///<summary>Waits without blocking a thread for <paramref name="condition"/> to hold under the router lock.<br/>
   /// Rechecks the condition on route updates and after recording peer advertisements. Returns false on<br/>
   /// timeout, leaving the last snapshot available for diagnostics. Exceptions propagate immediately.</summary>
   Task<bool> TryAwaitRoutingConditionAsync(Func<bool> condition, WaitTimeout timeout, CancellationToken cancellationToken = default);

   ///<summary>The synchronous form of <see cref="TryAwaitRoutingConditionAsync"/>, for a synchronous call:<br/>
   /// it blocks the calling thread, which such a call holds anyway, and the router's updates wake it directly, with no<br/>
   /// thread-pool thread.</summary>
   bool TryAwaitRoutingCondition(Func<bool> condition, WaitTimeout timeout, CancellationToken cancellationToken = default);
}
