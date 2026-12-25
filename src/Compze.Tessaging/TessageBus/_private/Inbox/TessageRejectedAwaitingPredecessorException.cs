using Compze.Internals.Contracts;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.TessageBus._private.Inbox;

class TessageRejectedAwaitingPredecessorException : TessageRejectedByInboxException
{
   internal long LastAdmittedSequenceNumber { get; }

   internal TessageRejectedAwaitingPredecessorException(TransportTessage.Incoming tessage, long lastAdmittedSequenceNumber)
      : base($"The inbox rejected tessage {tessage.TessageId} at {tessage.DeliveryStreamPosition._assert().NotNull()}: " +
             $"its predecessor in the stream has not been admitted yet: the last admitted is {lastAdmittedSequenceNumber}. The sender's sequence-ordered retry will redeliver the stream in order.") =>
      LastAdmittedSequenceNumber = lastAdmittedSequenceNumber;
}
