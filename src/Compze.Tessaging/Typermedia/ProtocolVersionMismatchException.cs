using Compze.Tessaging.Typermedia.Client;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.Typermedia;

///<summary>An endpoint uses another version of Compze's transport protocol than this process, so the two cannot<br/>
/// communicate. The message says which of them to upgrade.</summary>
///<remarks>
/// <para>It is in <see cref="NoHandlerForTypermediaTypeException.FailedConnections"/>. If a process with another<br/>
/// version has replaced one that the caller had discovered, at the same address, it is the inner exception of the<br/>
/// <see cref="HandlerUnavailableException"/> or <see cref="TessageNotExecutedException"/>. If the new process has<br/>
/// another address, only the message of the <see cref="HandlerUnavailableException"/> mentions it.</para>
/// <para>A program that starts the endpoint it calls can replace the endpoint's process with one that uses the<br/>
/// same Compze packages as itself, and make the call again.</para>
///</remarks>
public sealed class ProtocolVersionMismatchException : Exception
{
   internal ProtocolVersionMismatchException(int localProtocolVersion, int endpointProtocolVersion)
      : base($"The endpoint speaks version {endpointProtocolVersion} of Compze's transport protocol and this process speaks version {localProtocolVersion}, so they cannot converse. {ProtocolVersionDifference.GetUpgradeGuidance(localProtocolVersion, peerProtocolVersion: endpointProtocolVersion, peerProcessDescription: EndpointProcessDescription)}")
   {
      LocalProtocolVersion = localProtocolVersion;
      EndpointProtocolVersion = endpointProtocolVersion;
   }

   const string EndpointProcessDescription = "the endpoint's process";

   ///<summary>The protocol version of this process.</summary>
   public int LocalProtocolVersion { get; }

   ///<summary>The protocol version of the endpoint.</summary>
   public int EndpointProtocolVersion { get; }

   internal string UpgradeGuidance => ProtocolVersionDifference.GetUpgradeGuidance(LocalProtocolVersion, peerProtocolVersion: EndpointProtocolVersion, peerProcessDescription: EndpointProcessDescription);
}
