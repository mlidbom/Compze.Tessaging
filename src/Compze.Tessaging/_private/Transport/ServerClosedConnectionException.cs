using Compze.Tessaging._internal.Transport;

namespace Compze.Tessaging._private.Transport;

sealed class ServerClosedConnectionException : IOException
{
   internal ServerClosedConnectionException(Exception streamException) : base("The server had closed the connection.", streamException) {}
}
