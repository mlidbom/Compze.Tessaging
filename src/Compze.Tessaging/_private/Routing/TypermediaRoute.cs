using Compze.Tessaging._private.Transport;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Routing;

class TypermediaRoute
{
   internal EndpointConnection Connection { get; }

   internal EndpointId HandlerEndpointId => Connection.EndpointInformation.Id;

   internal EndpointAddress Address => Connection.RemoteAddress;

   internal RequestDestination Destination => Connection.Destination;

   internal TypermediaRoute(EndpointConnection connection) => Connection = connection;
}
