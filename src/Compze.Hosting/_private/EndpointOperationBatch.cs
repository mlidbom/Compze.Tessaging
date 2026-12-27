using Compze.Tessaging.Endpoints;
using Compze.Threading.Tasks;

namespace Compze.Hosting._private;

sealed class EndpointOperationBatch
{
   readonly string _operationName;
   readonly IReadOnlyList<(Endpoint Endpoint, Task Operation)> _operations;

   EndpointOperationBatch(string operationName, IReadOnlyList<(Endpoint Endpoint, Task Operation)> operations)
   {
      _operationName = operationName;
      _operations = operations;
   }

   internal static EndpointOperationBatch Run(string operationName, IEnumerable<Endpoint> endpoints, Func<Endpoint, Task> operation) =>
      new(operationName, [..endpoints.Select(endpoint => (endpoint, operation(endpoint)))]);

   internal async Task AwaitCompletionAsync() => await Task.WhenAll(_operations.Select(it => it.Operation)).caf(ConfigureAwaitOptions.SuppressThrowing);

   internal bool Succeeded => _operations.All(it => it.Operation.IsCompletedSuccessfully);

   internal IReadOnlyList<Endpoint> SuccessfulEndpoints => [.._operations.Where(it => it.Operation.IsCompletedSuccessfully).Select(it => it.Endpoint)];

   internal IReadOnlyList<EndpointOperationFailure> Failures =>
   [
      .._operations.SelectMany(it => GetFailures(it.Operation).Select(failure => new EndpointOperationFailure(it.Endpoint, _operationName, failure)))
   ];

   static IEnumerable<Exception> GetFailures(Task operation) => operation.IsCanceled ? [new TaskCanceledException(operation)] : operation.Exception?.InnerExceptions ?? [];
}
