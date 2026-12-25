using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging._internal.Transport;

class DeliveryStreamPosition
{
   internal EndpointId SenderEndpointId { get; }
   internal long SequenceNumber { get; }

   internal long PredecessorSequenceNumber { get; }

   internal DeliveryStreamPosition(EndpointId senderEndpointId, long sequenceNumber, long predecessorSequenceNumber)
   {
      SenderEndpointId = senderEndpointId;
      SequenceNumber = sequenceNumber;
      PredecessorSequenceNumber = predecessorSequenceNumber;
   }

   public override string ToString() => $"sequence number {SequenceNumber} (declared predecessor {PredecessorSequenceNumber}) in the delivery stream from sender {SenderEndpointId.Value}";
}
