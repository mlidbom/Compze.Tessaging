using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Transport;

interface IEndpointTransportServer
{
   EndpointAddress? Address { get; }

   Task StartAsync();
   Task StopAsync();
}
