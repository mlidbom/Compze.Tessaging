using Compze.Hosting.AcrossMachines;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging.IntegrationSpecifications.AcrossMachines;

static class NetworkEndpointRegistryTestingExtensions
{
   static readonly TimeSpan MembershipTimeout = TimeSpan.FromSeconds(20);
   static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);

   extension(NetworkEndpointRegistry @this)
   {
      internal IReadOnlyList<EndpointAddress> AwaitListedAddresses(params EndpointAddress[] addresses)
      {
         var deadline = DateTime.UtcNow + MembershipTimeout;
         while(true)
         {
            var listedAddresses = @this.ServerEndpointAddresses.OrderBy(it => it.Uri.AbsoluteUri, StringComparer.Ordinal).ToList();
            if(listedAddresses.ToHashSet().SetEquals(addresses) || DateTime.UtcNow >= deadline) return listedAddresses;
            @this.AwaitPossibleMembershipChange(PollInterval, CancellationToken.None);
         }
      }
   }
}
