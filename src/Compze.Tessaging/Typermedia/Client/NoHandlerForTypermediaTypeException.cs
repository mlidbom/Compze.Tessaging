using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.TessageTypes;
using Compze.Internals.SystemBX.ReflectionBX;

namespace Compze.Tessaging.Typermedia.Client;

///<summary>Thrown when a typermedia tessage's type has no handler anywhere the sender can reach: the sender is an endpoint, or a program with a<br/>
/// <see cref="TypermediaClient"/>. The send first waits for a handler to be reachable, up to the sender's handler-availability timeout. It throws this<br/>
/// once the timeout has expired, or at once when the endpoint is stopping or the client is being disposed, since it then waits for no other endpoint to connect.</summary>
///<remarks>The message distinguishes a handler that is known and down, because an endpoint discovered earlier serves the type, from one never seen, which is<br/>
/// almost certainly a deployment or configuration error. For an <see cref="IEndpointAddressedTypermediaTessage"/> only a handler in the<br/>
/// endpoint it is addressed to counts, and the message names that endpoint.</remarks>
///<remarks>When the registry that the sender finds endpoints through can't be read, the <see cref="Exception.InnerException"/> says why: the sender then<br/>
/// couldn't look for the handler. Without one, it looked, and no handler was there. An endpoint stops when it can't read its registry, so only the<br/>
/// exception of a <see cref="TypermediaClient"/> can have one.</remarks>
public class NoHandlerForTypermediaTypeException : TessageNotExecutedException
{
   NoHandlerForTypermediaTypeException(string message) : base(message) {}

   NoHandlerForTypermediaTypeException(string message, IReadOnlyDictionary<EndpointAddress, Exception> failedConnections, Exception? registryFailure)
      : base(message + DescribeFailedConnections(failedConnections) + DescribeRegistryFailure(registryFailure), registryFailure) =>
      FailedConnections = failedConnections;

   ///<summary>The addresses that the sender's registry lists, and where it could reach no process when it last tried, each with the reason: connecting to it failed, the process<br/>
   /// didn't answer in time which endpoint it is, or a call couldn't reach the process that was there before. The handler may be at one of them.</summary>
   ///<remarks>Each address that was registered as the sender started has been tried, unless the sender was stopped or disposed before. An address that was registered later may not<br/>
   /// have been tried yet as the call's time ran out, and is then not among these.</remarks>
   ///<remarks>A program that starts the endpoint it calls can act on a reason. With a <see cref="ProtocolVersionMismatchException"/>, the process there runs, and speaks<br/>
   /// another version of the transport's protocol: replace it with one that runs the same Compze packages. With an <see cref="IOException"/> or a<br/>
   /// <see cref="TimeoutException"/>, no process could be reached there.</remarks>
   public IReadOnlyDictionary<EndpointAddress, Exception> FailedConnections { get; } = new Dictionary<EndpointAddress, Exception>();

   internal static NoHandlerForTypermediaTypeException FromMissingRoute(Type tessageType, IReadOnlyList<EndpointId> knownHandlerEndpointIds, HandlerWaitEndReason waitEndReason,
                                                                        IReadOnlyDictionary<EndpointAddress, Exception> failedConnections, Exception? registryFailure) => new(
      $"No connected endpoint advertises a handler for the typermedia type {tessageType.GetFullNameCompilable()}. {waitEndReason.Description} "
      + (knownHandlerEndpointIds.Count == 0
            ? "No endpoint discovered so far serves the type: almost certainly a deployment or configuration error, unless the endpoint that serves it is only starting. It is not deployed, does not announce to the registry that is searched, or does not advertise the type."
            : $"Known endpoints whose last-known advertisement serves it: {string.Join(", ", knownHandlerEndpointIds)}: the handler is known and currently down."),
      failedConnections, registryFailure);

   internal static NoHandlerForTypermediaTypeException FromConnectedAddressedEndpointWithoutHandler(Type tessageType, EndpointId endpoint, HandlerWaitEndReason waitEndReason,
                                                                                                    IReadOnlyDictionary<EndpointAddress, Exception> failedConnections, Exception? registryFailure) => new(
      $"The typermedia tessage of type {tessageType.GetFullNameCompilable()} is addressed to endpoint {endpoint}, which is connected but advertises no handler for the type. {waitEndReason.Description} "
      + "Either the tessage was created with the id of the wrong endpoint, or that endpoint runs a version that does not handle the type.",
      failedConnections, registryFailure);

   internal static NoHandlerForTypermediaTypeException FromDisconnectedAddressedEndpoint(Type tessageType, EndpointId endpoint, bool isKnownHandler, HandlerWaitEndReason waitEndReason,
                                                                                         IReadOnlyDictionary<EndpointAddress, Exception> failedConnections, Exception? registryFailure) => new(
      $"The typermedia tessage of type {tessageType.GetFullNameCompilable()} is addressed to endpoint {endpoint}, which is not connected. {waitEndReason.Description} "
      + (isKnownHandler
            ? "It has been discovered before, and its last-known advertisement serves the type: it is currently down."
            : "It has never been discovered serving the type: it is not running, does not announce to the registry that is searched, or the tessage was created with the id of the wrong endpoint."),
      failedConnections, registryFailure);

   ///<summary>For a tessage addressed to the sending endpoint itself: its handlers are fixed when it is built, so there is nothing to wait for.</summary>
   internal static NoHandlerForTypermediaTypeException FromSendingEndpointWithoutHandler(Type tessageType, EndpointId endpoint) => new(
      $"The typermedia tessage of type {tessageType.GetFullNameCompilable()} is addressed to endpoint {endpoint}, the endpoint that sent it, which has no handler for the type.");

   static string DescribeFailedConnections(IReadOnlyDictionary<EndpointAddress, Exception> failedConnections) =>
      failedConnections.Count == 0
         ? ""
         : $" These registered addresses could not be connected to, and the handler may be at one of them: {string.Join(" ", failedConnections.Select(it => $"{it.Key.Uri}: {it.Value.Message}"))}";

   static string DescribeRegistryFailure(Exception? registryFailure) =>
      registryFailure == null
         ? ""
         : $" The registry of endpoints could not be read, so an endpoint that serves the type may be running: {registryFailure.Message}";
}
