using Compze.Tessaging.Typermedia.Client;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.Typermedia;

///<summary>The endpoint a call was for speaks another version of Compze's transport protocol than this process does, so the<br/>
/// two cannot converse: their processes run Compze packages that speak different versions. The call was never sent.</summary>
///<remarks>A caller finds it in <see cref="NoHandlerForTypermediaTypeException.FailedConnections"/>, by the endpoint's address: an endpoint or a<br/>
/// <see cref="TypermediaClient"/> can't ask an endpoint of another version what it serves, so a call that only such an endpoint could serve finds no handler.<br/>
/// When a process of another version has replaced one that the caller had discovered, at the same address, it's the <see cref="Exception.InnerException"/> of a<br/>
/// <see cref="HandlerUnavailableException"/>, or of a plain <see cref="TessageNotExecutedException"/> when the call itself found the new process. When that process is at<br/>
/// another address, only the message of the <see cref="HandlerUnavailableException"/> names it.</remarks>
///<remarks>A process that launches the endpoint it calls can recover: replace the endpoint's process with one that runs the same Compze packages as this one,<br/>
/// and make the call again. Otherwise it is for whoever deploys the two: its message names both versions, and says to upgrade the one that speaks<br/>
/// the older.</remarks>
public sealed class ProtocolVersionMismatchException : Exception
{
   internal ProtocolVersionMismatchException(int localProtocolVersion, int endpointProtocolVersion)
      : base($"The endpoint speaks version {endpointProtocolVersion} of Compze's transport protocol and this process speaks version {localProtocolVersion}, so they cannot converse. {ProtocolVersionDifference.GetUpgradeGuidance(localProtocolVersion, peerProtocolVersion: endpointProtocolVersion, peerProcessDescription: EndpointProcessDescription)}")
   {
      LocalProtocolVersion = localProtocolVersion;
      EndpointProtocolVersion = endpointProtocolVersion;
   }

   const string EndpointProcessDescription = "the endpoint's process";

   ///<summary>The version of Compze's transport protocol that this process speaks.</summary>
   public int LocalProtocolVersion { get; }

   ///<summary>The version of Compze's transport protocol that the endpoint speaks.</summary>
   public int EndpointProtocolVersion { get; }

   ///<summary>Says which of the two processes to upgrade: the one that speaks the older version.</summary>
   internal string UpgradeGuidance => ProtocolVersionDifference.GetUpgradeGuidance(LocalProtocolVersion, peerProtocolVersion: EndpointProtocolVersion, peerProcessDescription: EndpointProcessDescription);
}
