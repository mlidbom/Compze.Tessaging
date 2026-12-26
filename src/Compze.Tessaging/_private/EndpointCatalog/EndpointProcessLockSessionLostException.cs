using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging._private.EndpointCatalog;

class EndpointProcessLockSessionLostException : Exception
{
   internal EndpointProcessLockSessionLostException(EndpointConfiguration endpoint, Exception sessionLoss)
      : base($"The database session that held the process lock of endpoint '{endpoint.Name}' ({endpoint.Id}) was lost, because this process cannot reach the domain database. This also released the lock, so another process can now claim the endpoint. The endpoint stops. Restore the connection to the domain database before you start the endpoint again.",
             sessionLoss) {}
}
