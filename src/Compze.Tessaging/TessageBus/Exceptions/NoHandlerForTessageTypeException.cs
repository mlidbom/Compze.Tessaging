using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Peers._internal;

namespace Compze.Tessaging.TessageBus.Exceptions;

///<summary>Thrown when a tommand is sent, and neither the sending endpoint nor any endpoint it knows handles the<br/>
/// tommand's type.</summary>
///<remarks>
/// <para>The send first waits for such an endpoint to be discovered, up to the handler-availability timeout<br/>
/// (<see cref="EndpointBuilder.SetHandlerAvailabilityTimeout"/>). If the sending endpoint is stopping, it throws<br/>
/// at once. So before you stop an endpoint whose handlers send tommands, make sure that it has discovered the<br/>
/// receivers, with <see cref="IEndpoint.AwaitReadinessAsync"/>.</para>
/// <para>If the exception persists, the endpoint that handles the type is probably not deployed, or does not<br/>
/// announce itself in the registry that the sender uses.</para>
///</remarks>
public class NoHandlerForTessageTypeException : Exception
{
   NoHandlerForTessageTypeException(string message) : base(message) {}

   internal static NoHandlerForTessageTypeException Create(Type tommandType, HandlerWaitEndReason waitEndReason) => new(
      $"Nothing handles the tommand type {tommandType.GetFullNameCompilable()}: neither this endpoint's own handlers nor any known peer's advertisement. {waitEndReason.Description} "
      + "An endpoint that handles the type must be discovered at least once before sends can bind to it. If none ever is, that is almost certainly a deployment or configuration error: the handling endpoint is not deployed, does not announce to this endpoint's registry, or does not advertise the type.");
}
