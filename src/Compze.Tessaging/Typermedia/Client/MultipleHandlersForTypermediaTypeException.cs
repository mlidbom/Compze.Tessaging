using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging.Endpoints;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Typermedia.Client;

///<summary>Thrown when a typermedia tessage is executed while more than one connected endpoint advertises handling its type.<br/>
/// A typermedia tessage executes on exactly one handler, and with several live handlers there is no way to know which is<br/>
/// intended, so the send fails loud naming the endpoints — never a crash of the topology machinery and never a silent pick.<br/>
/// The send first waits for the ambiguity to resolve, up to the handler-availability timeout of the endpoint or <see cref="TypermediaClient"/> that sends:<br/>
/// a rolling replacement resolves it the moment the retiring endpoint retracts. It throws this once the<br/>
/// timeout has expired, or at once when the endpoint is stopping or the client is being disposed, since it then doesn't wait for the ambiguity to resolve.<br/>
/// An <see cref="IEndpointAddressedTypermediaTessage"/> never causes it: it names the endpoint it goes to.</summary>
///<remarks>Only endpoints that are connected count. The send goes out as soon as one endpoint that handles the type is connected, so a send made before the others<br/>
/// are, such as just after the sender's start, goes to that one.</remarks>
public class MultipleHandlersForTypermediaTypeException : TessageNotExecutedException
{
   //review: This exception is public, while its TessageBus counterpart,
   //   Dispatching.MultipleHandlersForTessageTypeException, is
   //   internal on purpose: a configuration bug isn't recoverable. Decide whether a caller can recover from this one (a rolling
   //   replacement may resolve the ambiguity, so a retry may succeed), and either make it internal too or say here why the two
   //   differ. (website-and-docs, 2026-11-24)

   MultipleHandlersForTypermediaTypeException(string message) : base(message) {}

   internal static MultipleHandlersForTypermediaTypeException FromAmbiguousRoutes(Type tessageType, IReadOnlyList<EndpointId> handlerEndpointIds, HandlerWaitEndReason waitEndReason) => new(
      $"More than one connected endpoint advertises handling the typermedia type {tessageType.GetFullNameCompilable()} ({string.Join(", ", handlerEndpointIds)}). {waitEndReason.Description} "
      + "A typermedia tessage executes on exactly one handler, and with several live handlers there is no way to know which is intended. " + Remedies);

   const string Remedies = "This happens when a replacement endpoint runs alongside the endpoint it replaces: retire one of them. "
                         + $"If several endpoints are meant to serve the type, make it an {nameof(IEndpointAddressedTypermediaTessage)}, so that each tessage names the endpoint it goes to.";
}
