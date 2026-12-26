using Compze.Tessaging._private.Routing;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Peers._internal;

namespace Compze.Tessaging._private.HandlerAvailability;

partial class HandlerAvailability
{
   ///<summary>The endpoints that an exactly-once tommand could be bound to: every connected handler of its type or, only when<br/>
   /// none is connected, every known one. It can be bound only to a <see cref="SoleCandidateId"/>.</summary>
   sealed class ReceiverCandidates
   {
      internal static ReceiverCandidates Get(ITessagingRouter router, IPeerRegistry peerRegistry, Type tommandType) =>
         router.GetConnectedTommandHandlerIds(tommandType) is { Count: > 0 } connectedHandlerIds
            ? new ReceiverCandidates(connectedHandlerIds, areConnected: true)
            : new ReceiverCandidates(peerRegistry.GetHandlerIds(tommandType), areConnected: false);

      ReceiverCandidates(IReadOnlyList<EndpointId> ids, bool areConnected)
      {
         Ids = ids;
         AreConnected = areConnected;
      }

      internal IReadOnlyList<EndpointId> Ids { get; }
      internal bool AreConnected { get; }

      internal EndpointId? SoleCandidateId => Ids.Count == 1 ? Ids[0] : null;
   }
}
