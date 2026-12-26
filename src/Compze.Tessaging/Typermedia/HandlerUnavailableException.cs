using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Typermedia.Client;

namespace Compze.Tessaging.Typermedia;

///<summary>Thrown when a remotable tuery or typermedia tommand cannot be sent because the endpoint that handles<br/>
/// its type, which the caller has discovered, is not available: it has stopped, has crashed, or cannot be reached.<br/>
/// To handle that a server is down, also catch <see cref="NoHandlerForTypermediaTypeException"/>, which is thrown<br/>
/// if the caller has never discovered the server.</summary>
///<remarks>
/// <para>The call first waits for the endpoint, up to the handler-availability timeout of the calling endpoint or<br/>
/// <see cref="TypermediaClient"/>. So an endpoint that only restarts does not cause it. It is thrown at once if<br/>
/// the calling endpoint is stopping or the client is being disposed. For an<br/>
/// <see cref="IEndpointAddressedTypermediaTessage"/>, only the endpoint that it is addressed to counts.</para>
/// <para>The inner exception says why the endpoint is not available, such as an<br/>
/// <see cref="EndpointStoppingBeforeExecutionException"/>, an <see cref="IOException"/> or a<br/>
/// <see cref="ProtocolVersionMismatchException"/>, or why the client cannot read its registry. It is null if<br/>
/// nothing has failed, such as when the endpoint has left the registry.</para>
///</remarks>
public sealed class HandlerUnavailableException : TessageNotExecutedException
{
   HandlerUnavailableException(string message, Exception? cause) : base(message, cause) {}

   internal static HandlerUnavailableException Create(Type tessageType, IReadOnlyList<EndpointId> handlers, HandlerWaitEndReason waitEndReason, Exception? reason,
                                                      IReadOnlyDictionary<EndpointAddress, Exception> failedConnections, Exception? registryFailure) => new(
      $"The typermedia type {tessageType.GetFullNameCompilable()} is handled by endpoint {string.Join(", ", handlers)}, which is known but currently unavailable. {waitEndReason.Description}"
      + (reason == null ? " The endpoint is not connected." : $" The endpoint is unavailable for this reason: {reason.Message}")
      + ConnectionFailures.Describe(failedConnections, registryFailure, possibleTargetDescription: "its next process"),
      reason ?? registryFailure);
}
