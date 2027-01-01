namespace Compze.Tessaging._private.Transport;

interface ITransportMessagePoster
{
   Task PostAsync(TransportTessage.Outgoing bestEffortTevent, RequestDestination destination, CancellationToken cancellationToken);

   Task PostAsync(IReadOnlyList<(TransportTessage.Outgoing Tessage, long PredecessorSequenceNumber)> exactlyOnceTessages, RequestDestination destination, CancellationToken cancellationToken);
}
