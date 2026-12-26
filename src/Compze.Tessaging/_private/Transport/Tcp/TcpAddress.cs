using System.Net;
using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Transport.Tcp;

static class TcpAddress
{
   const string Scheme = "compze.tcp";

   public static void AssertValidListenAddress(IPAddress listenAddress) =>
      Argument.Assert(!listenAddress.Equals(IPAddress.Any) && !listenAddress.Equals(IPAddress.IPv6Any),
                      $"The TCP transport cannot listen on {listenAddress}, because this address represents all network interfaces of the machine. The endpoint announces the address that it listens on, and other processes could not connect to this one. Specify the IP address of this machine at which the endpoint can be reached.");

   public static EndpointAddress CreateServerAddress(IPEndPoint listenAddress) => new(new Uri($"{Scheme}://{listenAddress}"));

   public static EndPoint GetEndPoint(EndpointAddress address)
   {
      Argument.Assert(address.Uri.Scheme == Scheme);
      return IPAddress.TryParse(address.Uri.DnsSafeHost, out var ipAddress)
                ? new IPEndPoint(ipAddress, address.Uri.Port)
                : new DnsEndPoint(address.Uri.IdnHost, address.Uri.Port);
   }
}
