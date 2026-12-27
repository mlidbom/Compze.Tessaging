using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Transport.FramedConnections;

interface IConnectionOpener
{
   Stream OpenConnection(EndpointAddress address, CancellationToken cancellationToken);
}
