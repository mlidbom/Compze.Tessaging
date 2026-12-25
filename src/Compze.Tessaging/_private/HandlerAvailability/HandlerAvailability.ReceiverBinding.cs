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
      EndpointId? _receiverId;
      IReadOnlyList<EndpointId> _knownHandlerIds = [];
      bool _isEndpointStopping;

      internal ReceiverBinding(HandlerAvailability availability, Type tommandType)
      {
         _availability = availability;
         _tommandType = tommandType;
      }

      internal bool IsSettled()
      {
         _isEndpointStopping = _availability._router.IsStopRequested;
         return TryBind() || _isEndpointStopping;
      }

      bool TryBind()
      {
         var liveConnection = _availability._router.FindLiveHandlerConnection(_tommandType);
         if(liveConnection != null)
         {
            _receiverId = liveConnection.EndpointInformation.Id;
            return true;
         }

         _knownHandlerIds = _availability._peerRegistry.GetHandlerIds(_tommandType);
         if(_knownHandlerIds.Count != 1) return false;
         _receiverId = _knownHandlerIds[0];
         return true;
      }

      internal EndpointId GetReceiverIdOrThrow()
      {
         if(_receiverId != null) return _receiverId;

         //todo: Name the registered endpoints that can't be connected to, such as one that speaks another wire protocol version, as
         //   NoHandlerForTypermediaTypeException does from ITypermediaRouter.FailedConnections: the receiver may be one
         //   of theirs. HandlerAvailability.AwaitHandlersAsync's EndpointNotReadyException says nothing of versions either.
         var waitEndReason = _availability.GetWaitEndReason(_isEndpointStopping);
         throw _knownHandlerIds.Count == 0
                  ? NoHandlerForTessageTypeException.Create(_tommandType, waitEndReason)
                  : MultipleHandlersForTessageTypeException.Create(_tommandType, _knownHandlerIds, waitEndReason);
      }
   }
}
