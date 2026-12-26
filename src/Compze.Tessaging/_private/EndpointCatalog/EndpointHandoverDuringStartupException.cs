using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging._private.EndpointCatalog;

class EndpointHandoverDuringStartupException : Exception
{
   internal EndpointHandoverDuringStartupException(EndpointConfiguration endpoint, OperationCanceledException interruption)
      : base($"The start of endpoint '{endpoint.Name}' ({endpoint.Id}) was interrupted, because another process requested the endpoint. The endpoint hands over to that process instead of starting. Its {nameof(IEndpoint.Stopped)} task completes when the handover has completed.",
             interruption) {}
}
