using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Typermedia.Client;

namespace Compze.Tessaging.Typermedia;

///<summary>Thrown when the endpoint that handles a typermedia tessage's type is known, since the sender has discovered it, but it wasn't available in time: it has stopped,<br/>
/// crashed or can't be reached, and no next process of it has come. The sender is an endpoint, or a program with a <see cref="TypermediaClient"/>.</summary>
///<remarks>An endpoint that restarts doesn't cause it by itself. The call waits for the endpoint's next process, up to the sender's handler-availability timeout, and throws this once<br/>
/// the timeout has expired. It throws at once when the endpoint that sends is itself stopping, or the client is being disposed.</remarks>
///<remarks>The <see cref="Exception.InnerException"/> says why the endpoint isn't available, as the sender last found it at the endpoint's address: such as an<br/>
/// <see cref="EndpointStoppingBeforeExecutionException"/> when it was stopping, an <see cref="IOException"/> when no process could be reached, or a<br/>
/// <see cref="ProtocolVersionMismatchException"/> when the process there now speaks another version of the transport's protocol. When there is no such failure, and a client can't read its<br/>
/// registry, it's that failure, since the client then can't look for the next process. It's null when nothing has failed: the endpoint has left the registry, or a sender that<br/>
/// remembers its peers in its database hasn't found it since the sender's start. The message names the endpoints that are known to handle the type.</remarks>
///<remarks><b>To handle that a server is down, catch <see cref="NoHandlerForTypermediaTypeException"/> too.</b> A sender that has never discovered the server, such as a client that was<br/>
/// built while the server was down, can't know what the server handles, and throws that one.</remarks>
///<remarks>For an <see cref="IEndpointAddressedTypermediaTessage"/> only the endpoint that it is addressed to counts.</remarks>
public sealed class HandlerUnavailableException : TessageNotExecutedException
{
   HandlerUnavailableException(string message, Exception? cause) : base(message, cause) {}

   ///<param name="tessageType">The type of the tessage that couldn't be sent.</param>
   ///<param name="handlers">The endpoints that are known to handle it.</param>
   ///<param name="waitEndReason">Why the sender doesn't wait any longer.</param>
   ///<param name="reason">Why the last process couldn't take a call, if that is known.</param>
   ///<param name="failedConnections">The registered addresses where no process can be reached: the next process may be at one of them.</param>
   ///<param name="registryFailure">Why the registry can't be read, if it can't.</param>
   internal static HandlerUnavailableException Create(Type tessageType, IReadOnlyList<EndpointId> handlers, HandlerWaitEndReason waitEndReason, Exception? reason,
                                                      IReadOnlyDictionary<EndpointAddress, Exception> failedConnections, Exception? registryFailure) => new(
      $"The typermedia type {tessageType.GetFullNameCompilable()} is handled by endpoint {string.Join(", ", handlers)}, which is known but currently unavailable. {waitEndReason.Description}"
      + (reason == null ? " No process of it is connected now." : $" Why it is unavailable: {reason.Message}")
      + ConnectionFailures.Describe(failedConnections, registryFailure, whatMayBeThere: "its next process"),
      reason ?? registryFailure);
}
