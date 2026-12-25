using Compze.Tessaging.Typermedia;

namespace Compze.Tessaging._private.Transport;

static class ProtocolVersionDifference
{
   internal static string GetUpgradeGuidance(int localProtocolVersion, int peerProtocolVersion, string peerProcessDescription) =>
      $"Upgrade the Compze packages of {(localProtocolVersion < peerProtocolVersion ? "this process" : peerProcessDescription)}, which speaks the older version.";
}
