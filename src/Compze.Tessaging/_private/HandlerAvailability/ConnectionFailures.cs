using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.HandlerAvailability;

static class ConnectionFailures
{
   internal static string Describe(IReadOnlyDictionary<EndpointAddress, Exception> failedConnections, Exception? registryFailure, string whatMayBeThere) =>
      (failedConnections.Count == 0
          ? ""
          : $" These registered addresses could not be connected to, and {whatMayBeThere} may be at one of them: {string.Join(" ", failedConnections.Select(it => $"{it.Key.Uri}: {it.Value.Message}"))}")
    + (registryFailure == null
          ? ""
          : $" The registry of endpoints could not be read, so {whatMayBeThere} may be running: {registryFailure.Message}");
}
