using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging._private.EndpointCatalog;

class EndpointHandoverDuringStartupException : Exception
{
   internal EndpointHandoverDuringStartupException(EndpointConfiguration endpoint, OperationCanceledException interruption)
      : base($"The start of endpoint '{endpoint.Name}' ({endpoint.Id}) was interrupted: another process requested the endpoint during the start, so the endpoint hands itself over to that process instead of starting. Its {nameof(IEndpoint.Stopped)} task completes once it has handed itself over.",
             interruption) {}
}
