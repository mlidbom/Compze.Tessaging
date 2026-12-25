using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Routing;

sealed class EndpointInstanceSupersededException : Exception
{
   internal EndpointInstanceSupersededException(EndpointConfiguration endpoint, EndpointInstance stoppingInstance, EndpointInstance newerInstance, EndpointAddress newerInstanceAddress)
      : base($"Endpoint '{endpoint.Name}' ({endpoint.Id}) stops: a newer instance of it runs at {newerInstanceAddress.Uri}, and supersedes this one. "
           + $"This instance, {stoppingInstance.Id}, started at {stoppingInstance.StartedAt:O}; the newer one, {newerInstance.Id}, started at {newerInstance.StartedAt:O}, each by the clock of its own machine.") {}
}
