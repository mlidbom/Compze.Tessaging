using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging.TessageBus._private.TessageHandling.Dispatching;

class MultipleHandlersForTessageTypeException : Exception
{
   MultipleHandlersForTessageTypeException(string message) : base(message) {}

   internal static MultipleHandlersForTessageTypeException Create(Type tommandType, IReadOnlyList<EndpointId> knownHandlerIds, HandlerWaitEndReason waitEndReason) => new(
      $"More than one known peer advertises handling the tommand type {tommandType.GetFullNameCompilable()} ({string.Join(", ", knownHandlerIds)}), and none of them is live. {waitEndReason.Description} "
      + "A tommand binds to one specific receiver at send time, and with several known handlers there is no way to know which is current. This happens after a handler replacement whose retired endpoint is still known: bring the current handler up, so the send binds to the live one.");
}
