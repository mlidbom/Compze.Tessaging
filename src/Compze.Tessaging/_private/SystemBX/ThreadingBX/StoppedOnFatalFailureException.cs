using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging._private.SystemBX.ThreadingBX;

class StoppedOnFatalFailureException : AggregateException
{
   internal StoppedOnFatalFailureException(string message, IEnumerable<Exception> failures) : base(message, failures) {}
}
