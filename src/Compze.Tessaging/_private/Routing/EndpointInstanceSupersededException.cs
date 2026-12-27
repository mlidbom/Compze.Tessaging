using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Routing;

sealed class EndpointInstanceSupersededException : Exception
{
   internal EndpointInstanceSupersededException(EndpointConfiguration endpoint, EndpointInstance stoppingInstance, EndpointInstance newerInstance, EndpointAddress newerInstanceAddress)
      : base($"Endpoint '{endpoint.Name}' ({endpoint.Id}) stops, because a newer instance of it is running at {newerInstanceAddress.Uri}. "
           + $"This instance, {stoppingInstance.Id}, started at {stoppingInstance.StartedAt:O}. The newer instance, {newerInstance.Id}, started at {newerInstance.StartedAt:O}. Each time is from the clock of the instance's own machine.") {}
}
