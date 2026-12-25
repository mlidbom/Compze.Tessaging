using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Transport;

interface ITransportMessagePoster
{
   Task PostAsync(TransportTessage.Outgoing bestEffortTevent, EndpointAddress endPointAddress, CancellationToken cancellationToken);

   Task PostAsync(IReadOnlyList<(TransportTessage.Outgoing Tessage, long PredecessorSequenceNumber)> exactlyOnceTessages, EndpointAddress endPointAddress, CancellationToken cancellationToken);
}
