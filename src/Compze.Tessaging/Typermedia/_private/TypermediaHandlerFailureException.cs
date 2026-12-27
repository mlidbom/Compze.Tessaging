namespace Compze.Tessaging.Typermedia._private;

sealed class TypermediaHandlerFailureException(Exception cause, bool isRetryable) : Exception(cause.Message, cause)
{
   internal bool IsRetryable { get; } = isRetryable;
}
