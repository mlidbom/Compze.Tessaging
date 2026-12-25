using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Hosting.AcrossMachines._private;

sealed class EndpointAnnouncement
{
   internal EndpointAnnouncement(EndpointId endpointId, EndpointAddress address)
   {
      EndpointId = endpointId;
      Address = address;
   }

   internal EndpointId EndpointId { get; }
   internal EndpointAddress Address { get; }
}
