using Compze.Tessaging.Endpoints;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.TessageBus._private.Outbox;

// ReSharper disable once ClassCannotBeInstantiated False positive: Outbox..cs creates the instance.
partial class Outbox
{
   internal sealed class NumberingRoundResult
   {
      internal static readonly NumberingRoundResult Empty = new([], new HashSet<(EndpointId, TessageId)>(), hasUnnumberedTessages: false);

      internal NumberingRoundResult(IReadOnlyList<(EndpointId ReceiverId, TransportTessage.Outgoing Tessage)> numberedTessages, IReadOnlySet<(EndpointId ReceiverId, TessageId TessageId)> heldTevents, bool hasUnnumberedTessages)
      {
         NumberedTessages = numberedTessages;
         DeliverableTessages = [..numberedTessages.Where(it => !heldTevents.Contains((it.ReceiverId, it.Tessage.TessageId)))];
         HasUnnumberedTessages = hasUnnumberedTessages;
      }

      internal IReadOnlyList<(EndpointId ReceiverId, TransportTessage.Outgoing Tessage)> NumberedTessages { get; }

      internal IReadOnlyList<(EndpointId ReceiverId, TransportTessage.Outgoing Tessage)> DeliverableTessages { get; }

      internal bool HasUnnumberedTessages { get; }
   }
}
