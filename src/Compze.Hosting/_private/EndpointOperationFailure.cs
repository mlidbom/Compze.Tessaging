using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints;

namespace Compze.Hosting._private;

sealed class EndpointOperationFailure
{
   readonly Endpoint _endpoint;
   readonly string _operationName;

   internal EndpointOperationFailure(Endpoint endpoint, string operationName, Exception failure)
   {
      _endpoint = endpoint;
      _operationName = operationName;
      Failure = failure;
   }

   internal Exception Failure { get; }

   internal bool WasCancelled => Failure is OperationCanceledException;

   string Description => $"endpoint '{_endpoint.Name}' ({_endpoint.Id}) failed to {_operationName} with {Failure.GetType().Name}";

   internal static AggregateException CreateAggregateException(IReadOnlyList<EndpointOperationFailure> failures, string? context = null)
   {
      Argument.Assert(failures.Count > 0);
      var descriptions = string.Join("; ", failures.Select(it => it.Description));
      var message = context is null ? $"{char.ToUpperInvariant(descriptions[0])}{descriptions[1..]}." : $"{context}, and {descriptions}.";
      return new AggregateException(message, failures.Select(it => it.Failure));
   }
}
