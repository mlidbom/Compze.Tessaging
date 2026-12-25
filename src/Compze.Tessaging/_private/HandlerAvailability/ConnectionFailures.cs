using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.HandlerAvailability;

static class ConnectionFailures
{
   internal static string Describe(IReadOnlyDictionary<EndpointAddress, Exception> failedConnections, Exception? registryFailure, string targetDescription) =>
      (failedConnections.Count == 0
          ? ""
          : $" These registered addresses could not be connected to, and {targetDescription} may be at one of them: {string.Join(" ", failedConnections.Select(it => $"{it.Key.Uri}: {it.Value.Message}"))}")
    + (registryFailure == null
          ? ""
          : $" The registry of endpoints could not be read, so {targetDescription} may be running: {registryFailure.Message}");
}
