namespace Compze.Tessaging.Endpoints.Discovery._internal;

interface IHandoverAwareEndpointAddressAnnouncer : IEndpointAddressAnnouncer
{
   void RetractEndpointAddressForSuccessor(EndpointId endpointId, EndpointAddress address, TimeSpan successorAnnouncementTimeout);
}
