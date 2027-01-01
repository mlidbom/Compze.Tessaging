using Compze.Tessaging.Endpoints._private;

namespace Compze.Tessaging._private.Transport;

sealed class EndpointInstanceMismatchException : IOException
{
   internal EndpointInstanceMismatchException(EndpointInstance expected, EndpointInstance reached)
      : base($"The request was not sent, because it is meant for {expected}, but {reached} listens at the address.") {}
}
