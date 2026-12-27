using Compze.Tessaging.Typermedia;

namespace Compze.Tessaging._private.Transport;

sealed class DeliveryRejectedAwaitingPredecessorException : TessageNotExecutedException
{
   internal long LastAdmittedSequenceNumber { get; }

   internal DeliveryRejectedAwaitingPredecessorException(string details, long lastAdmittedSequenceNumber) : base(details) =>
      LastAdmittedSequenceNumber = lastAdmittedSequenceNumber;
}
