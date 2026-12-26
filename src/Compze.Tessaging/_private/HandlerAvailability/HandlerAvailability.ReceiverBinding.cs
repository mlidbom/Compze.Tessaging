using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageBus.Exceptions;
using Compze.Tessaging.TessageBus._private.TessageHandling.Dispatching;

namespace Compze.Tessaging._private.HandlerAvailability;

partial class HandlerAvailability
{
   sealed class ReceiverBinding
   {
      readonly HandlerAvailability _availability;
      readonly Type _tommandType;
      ReceiverCandidates? _candidates;
      bool _isEndpointStopping;

      internal ReceiverBinding(HandlerAvailability availability, Type tommandType)
      {
         _availability = availability;
         _tommandType = tommandType;
      }

      internal bool IsSettled()
      {
         _isEndpointStopping = _availability._router.IsStopRequested;
         _candidates = _availability.GetReceiverCandidates(_tommandType);
         return _candidates.SoleCandidateId != null || _isEndpointStopping;
      }

      internal EndpointId GetReceiverIdOrThrow()
      {
         var candidates = _candidates._assert().NotNull();
         if(candidates.SoleCandidateId is {} receiverId) return receiverId;

         //todo: Name the registered endpoints that can't be connected to, such as one that speaks another wire protocol version, as
         //   NoHandlerForTypermediaTypeException does from ITypermediaRouter.FailedConnections: the receiver may be one
         //   of theirs. HandlerAvailability.AwaitHandlersAsync's EndpointNotReadyException says nothing of versions either.
         var waitEndReason = _availability.GetWaitEndReason(_isEndpointStopping);
         throw candidates switch
         {
            { Ids.Count: 0 }       => NoHandlerForTessageTypeException.Create(_tommandType, waitEndReason),
            { AreConnected: true } => MultipleHandlersForTessageTypeException.FromConnectedHandlers(_tommandType, candidates.Ids, waitEndReason),
            _                      => MultipleHandlersForTessageTypeException.FromUnconnectedHandlers(_tommandType, candidates.Ids, waitEndReason)
         };
      }
   }
}
