using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging.TessageBus._private.TessageHandling.Dispatching;

class MultipleHandlersForTessageTypeException : Exception
{
   MultipleHandlersForTessageTypeException(string message) : base(message) {}

   internal static MultipleHandlersForTessageTypeException Create(Type tommandType, IReadOnlyList<EndpointId> knownHandlerIds, HandlerWaitEndReason waitEndReason) => new(
      $"More than one known peer handles the tommand type {tommandType.GetFullNameCompilable()} ({string.Join(", ", knownHandlerIds)}), and none of them is connected. {waitEndReason.Description} "
      + "A tommand is bound to one receiver when it is sent, and the intended receiver cannot be determined. This happens when an endpoint has replaced another one that is still known. Start the endpoint that is to handle the type. When it is connected, the tommand can be sent, and is bound to it.");
}
