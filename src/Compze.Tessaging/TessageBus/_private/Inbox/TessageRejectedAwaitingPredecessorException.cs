using Compze.Internals.Contracts;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.TessageBus._private.Inbox;

class TessageRejectedAwaitingPredecessorException : TessageRejectedByInboxException
{
   internal long LastAdmittedSequenceNumber { get; }

   internal TessageRejectedAwaitingPredecessorException(TransportTessage.Incoming tessage, long lastAdmittedSequenceNumber)
      : base($"The inbox rejected tessage {tessage.TessageId} at {tessage.DeliveryStreamPosition._assert().NotNull()}, " +
             $"because its predecessor in the stream has not been admitted yet. The last admitted sequence number is {lastAdmittedSequenceNumber}. The sender retries the delivery in order.") =>
      LastAdmittedSequenceNumber = lastAdmittedSequenceNumber;
}
