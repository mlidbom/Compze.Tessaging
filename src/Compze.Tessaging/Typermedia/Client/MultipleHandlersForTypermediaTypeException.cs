using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging.Endpoints;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Typermedia.Client;

///<summary>Thrown when a remotable tuery or typermedia tommand cannot be sent because several connected endpoints<br/>
/// handle its type. The message names them. For an API that several endpoints serve, use an<br/>
/// <see cref="IEndpointAddressedTypermediaTessage"/>, which never causes this.</summary>
///<remarks>
/// <para>The call first waits until only one of the endpoints is connected, such as when one replaces another, up<br/>
/// to the handler-availability timeout of the calling endpoint or <see cref="TypermediaClient"/>. It is thrown at<br/>
/// once if the calling endpoint is stopping or the client is being disposed.</para>
/// <para>Only connected endpoints count. So a call made before the caller has connected to the others does not<br/>
/// throw, but goes to the first one.</para>
///</remarks>
public class MultipleHandlersForTypermediaTypeException : TessageNotExecutedException
{
   //review: This exception is public, while its TessageBus counterpart,
   //   Dispatching.MultipleHandlersForTessageTypeException, is
   //   internal on purpose: a configuration bug isn't recoverable. Decide whether a caller can recover from this one (a rolling
   //   replacement may resolve the ambiguity, so a retry may succeed), and either make it internal too or say here why the two
   //   differ. (website-and-docs, 2026-11-24)

   MultipleHandlersForTypermediaTypeException(string message) : base(message) {}

   internal static MultipleHandlersForTypermediaTypeException FromAmbiguousRoutes(Type tessageType, IReadOnlyList<EndpointId> handlerEndpointIds, HandlerWaitEndReason waitEndReason) => new(
      $"More than one connected endpoint handles the typermedia type {tessageType.GetFullNameCompilable()} ({string.Join(", ", handlerEndpointIds)}). {waitEndReason.Description} "
      + "A typermedia tessage is executed by exactly one handler, and the intended handler cannot be determined. " + Remedies);

   const string Remedies = "This happens when a replacement endpoint runs at the same time as the endpoint that it replaces. In that case, stop one of them. "
                         + $"If several endpoints are meant to serve the type, make it an {nameof(IEndpointAddressedTypermediaTessage)}, so that each tessage contains the id of the endpoint that it is sent to.";
}
