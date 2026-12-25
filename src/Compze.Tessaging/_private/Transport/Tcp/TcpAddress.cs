using System.Net;
using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging._private.Transport.Tcp;

static class TcpAddress
{
   const string Scheme = "compze.tcp";

   public static void AssertValidListenAddress(IPAddress listenAddress) =>
      Argument.Assert(!listenAddress.Equals(IPAddress.Any) && !listenAddress.Equals(IPAddress.IPv6Any),
                      $"The TCP transport cannot listen on {listenAddress}: that stands for every network interface of this machine, and the address listened on is the address the endpoint announces, which nothing could connect to. Declare the one address of this machine the endpoint is to be reached at.");

   public static EndpointAddress CreateServerAddress(IPEndPoint listenAddress) => new(new Uri($"{Scheme}://{listenAddress}"));

   public static EndPoint GetEndPoint(EndpointAddress address)
   {
      Argument.Assert(address.Uri.Scheme == Scheme);
      return IPAddress.TryParse(address.Uri.DnsSafeHost, out var ipAddress)
                ? new IPEndPoint(ipAddress, address.Uri.Port)
                : new DnsEndPoint(address.Uri.IdnHost, address.Uri.Port);
   }
}
