using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.TessageTypes;
using Compze.Internals.SystemBX.ReflectionBX;

namespace Compze.Tessaging.Typermedia.Client;

///<summary>Thrown when a remotable tuery or typermedia tommand cannot be sent because the caller has discovered no<br/>
/// endpoint that handles its type. To handle that a server is down, also catch<br/>
/// <see cref="HandlerUnavailableException"/>, which is thrown if the caller has discovered the server before.</summary>
///<remarks>
/// <para>The call first waits for such an endpoint, up to the handler-availability timeout of the calling endpoint<br/>
/// or <see cref="TypermediaClient"/>. It is thrown at once if the calling endpoint is stopping or the client is<br/>
/// being disposed. For an <see cref="IEndpointAddressedTypermediaTessage"/>, only the endpoint that it is<br/>
/// addressed to counts.</para>
/// <para>If the endpoint is running, it probably does not announce itself in the registry that the caller uses, or<br/>
/// does not handle the type.</para>
/// <para>If a client cannot read its registry, the inner exception says why. Otherwise it is null.</para>
///</remarks>
public class NoHandlerForTypermediaTypeException : TessageNotExecutedException
{
   NoHandlerForTypermediaTypeException(string message) : base(message) {}

   NoHandlerForTypermediaTypeException(string message, IReadOnlyDictionary<EndpointAddress, Exception> failedConnections, Exception? registryFailure)
      : base(message + ConnectionFailures.Describe(failedConnections, registryFailure, possibleTargetDescription: "the handler"), registryFailure) =>
      FailedConnections = failedConnections;

   ///<summary>The registered addresses at which the caller could reach no endpoint when it last tried, each with<br/>
   /// the reason. The endpoint that handles the type may be at one of them.</summary>
   ///<remarks>
   /// <para>With a <see cref="ProtocolVersionMismatchException"/>, the endpoint runs, but uses another version of<br/>
   /// Compze. With an <see cref="IOException"/> or a <see cref="TimeoutException"/>, no process could be reached.</para>
   /// <para>The caller has tried every address that was registered when it started. An address that was registered<br/>
   /// later may not have been tried yet, and is then missing here.</para>
   ///</remarks>
   public IReadOnlyDictionary<EndpointAddress, Exception> FailedConnections { get; } = new Dictionary<EndpointAddress, Exception>();

   internal static NoHandlerForTypermediaTypeException FromUnknownHandler(Type tessageType, HandlerWaitEndReason waitEndReason,
                                                                          IReadOnlyDictionary<EndpointAddress, Exception> failedConnections, Exception? registryFailure) => new(
      $"No endpoint that has been discovered handles the typermedia type {tessageType.GetFullNameCompilable()}. {waitEndReason.Description} "
      + "The endpoint that handles the type may be down, or may still be starting. Otherwise, this is almost certainly a deployment or configuration error: the endpoint is not deployed, does not announce its address to the registry that is searched, or does not advertise the type.",
      failedConnections, registryFailure);

   internal static NoHandlerForTypermediaTypeException FromConnectedAddressedEndpointWithoutHandler(Type tessageType, EndpointId endpoint, HandlerWaitEndReason waitEndReason,
                                                                                                    IReadOnlyDictionary<EndpointAddress, Exception> failedConnections, Exception? registryFailure) => new(
      $"The typermedia tessage of type {tessageType.GetFullNameCompilable()} is addressed to endpoint {endpoint}, which is connected but advertises no handler for the type. {waitEndReason.Description} "
      + "Either the tessage was created with the id of the wrong endpoint, or that endpoint runs a version that does not handle the type.",
      failedConnections, registryFailure);

   internal static NoHandlerForTypermediaTypeException FromUnknownAddressedEndpoint(Type tessageType, EndpointId endpoint, HandlerWaitEndReason waitEndReason,
                                                                                    IReadOnlyDictionary<EndpointAddress, Exception> failedConnections, Exception? registryFailure) => new(
      $"The typermedia tessage of type {tessageType.GetFullNameCompilable()} is addressed to endpoint {endpoint}, which is not connected. {waitEndReason.Description} "
      + "No endpoint with this id that handles the type has been discovered. Either the endpoint is not running, or it does not announce its address to the registry that is searched, or the tessage was created with the id of the wrong endpoint.",
      failedConnections, registryFailure);

   internal static NoHandlerForTypermediaTypeException FromSendingEndpointWithoutHandler(Type tessageType, EndpointId endpoint) => new(
      $"The typermedia tessage of type {tessageType.GetFullNameCompilable()} is addressed to endpoint {endpoint}, the endpoint that sent it, which has no handler for the type.");
}
