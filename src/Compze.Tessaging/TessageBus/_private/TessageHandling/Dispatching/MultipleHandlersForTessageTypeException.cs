using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging.TessageBus._private.TessageHandling.Dispatching;

class MultipleHandlersForTessageTypeException : Exception
{
   MultipleHandlersForTessageTypeException(string message) : base(message) {}

   internal static MultipleHandlersForTessageTypeException FromUnconnectedHandlers(Type tommandType, IReadOnlyList<EndpointId> knownHandlerIds, HandlerWaitEndReason waitEndReason) => new(
      $"More than one known peer handles the tommand type {tommandType.GetFullNameCompilable()} ({string.Join(", ", knownHandlerIds)}), and none of them is connected. {waitEndReason.Description} "
      + "A tommand is bound to one receiver when it is sent, and the intended receiver cannot be determined. This happens when an endpoint has replaced another one that is still known. Start the endpoint that is to handle the type. When it is connected, the tommand can be sent, and is bound to it.");

   internal static MultipleHandlersForTessageTypeException FromConnectedHandlers(Type tommandType, IReadOnlyList<EndpointId> connectedHandlerIds, HandlerWaitEndReason waitEndReason) => new(
      $"More than one connected endpoint handles the tommand type {tommandType.GetFullNameCompilable()} ({string.Join(", ", connectedHandlerIds)}). {waitEndReason.Description} "
      + "A tommand is bound to one receiver when it is sent, and the intended receiver cannot be determined. This happens when a handler has been moved to another endpoint, and the endpoint that had it before is still running. In that case, stop the one that should no longer handle the type.");
}
