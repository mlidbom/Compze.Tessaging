using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging.TessageBus._private.TessageHandling.Dispatching;

class MultipleHandlersForTessageTypeException : Exception
{
   MultipleHandlersForTessageTypeException(string message) : base(message) {}

   internal static MultipleHandlersForTessageTypeException FromUnconnectedHandlers(Type tommandType, IReadOnlyList<EndpointId> knownHandlerIds, HandlerWaitEndReason waitEndReason) => new(
      $"More than one known peer advertises handling the tommand type {tommandType.GetFullNameCompilable()} ({string.Join(", ", knownHandlerIds)}), and none of them is live. {waitEndReason.Description} "
      + "A tommand binds to one specific receiver at send time, and with several known handlers there is no way to know which is current. This happens after a handler replacement whose retired endpoint is still known: bring the current handler up, so the send binds to the live one.");

   internal static MultipleHandlersForTessageTypeException FromConnectedHandlers(Type tommandType, IReadOnlyList<EndpointId> connectedHandlerIds, HandlerWaitEndReason waitEndReason) => new(
      $"More than one connected endpoint advertises handling the tommand type {tommandType.GetFullNameCompilable()} ({string.Join(", ", connectedHandlerIds)}). {waitEndReason.Description} "
      + "A tommand binds to one specific receiver at send time, and with several connected handlers there is no way to know which is intended. This happens when a handler has moved to another endpoint while the endpoint it moved from still runs: stop the one that should no longer handle the type, or replace it with a version that no longer handles it.");
}
