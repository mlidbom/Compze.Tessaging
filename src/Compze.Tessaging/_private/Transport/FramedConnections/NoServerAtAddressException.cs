namespace Compze.Tessaging._private.Transport.FramedConnections;

sealed class NoServerAtAddressException : IOException
{
   internal NoServerAtAddressException(string message, Exception? cause = null) : base(message, cause) {}
}
