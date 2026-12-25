using Compze.Tessaging.Endpoints;
using Compze.Tessaging._private.SystemBX.ThreadingBX;

namespace Compze.Tessaging._private.EndpointCatalog;

class EndpointProcessLockSessionLostException : Exception
{
   internal EndpointProcessLockSessionLostException(EndpointConfiguration endpoint, Exception sessionDeath)
      : base($"The database session holding the process lock for endpoint '{endpoint.Name}' ({endpoint.Id}) died: the domain database is unreachable from this process, and the lock is thereby released, so another process may now claim the endpoint. The endpoint stops: restore connectivity before starting it again.",
             sessionDeath) {}
}
