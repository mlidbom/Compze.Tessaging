using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.HandlerAvailability;

///<summary>Describes why the endpoint that a call waited for may be running without having been found, for the exception that the call throws.</summary>
static class ConnectionFailures
{
   ///<param name="failedConnections">The registered addresses where no process can be reached, each with the reason.</param>
   ///<param name="registryFailure">Why the registry can't be read, if it can't.</param>
   ///<param name="whatMayBeThere">What the call waited for, and may be at one of the addresses.</param>
   ///<returns>Sentences that follow others, each with a space before it. Empty when nothing has failed.</returns>
   internal static string Describe(IReadOnlyDictionary<EndpointAddress, Exception> failedConnections, Exception? registryFailure, string whatMayBeThere) =>
      (failedConnections.Count == 0
          ? ""
          : $" These registered addresses could not be connected to, and {whatMayBeThere} may be at one of them: {string.Join(" ", failedConnections.Select(it => $"{it.Key.Uri}: {it.Value.Message}"))}")
    + (registryFailure == null
          ? ""
          : $" The registry of endpoints could not be read, so {whatMayBeThere} may be running: {registryFailure.Message}");
}
