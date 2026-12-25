using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Routing;

sealed class EndpointInstanceSupersededException : Exception
{
   internal EndpointInstanceSupersededException(EndpointConfiguration endpoint, EndpointInstance stopping, EndpointInstance newer, EndpointAddress newerInstanceAddress)
      : base($"Endpoint '{endpoint.Name}' ({endpoint.Id}) stops: a newer instance of it runs at {newerInstanceAddress.Uri}, and supersedes this one. "
           + $"This instance, {stopping.Id}, started at {stopping.StartedAt:O}; the newer one, {newer.Id}, started at {newer.StartedAt:O}, each by the clock of its own machine.") {}
}
