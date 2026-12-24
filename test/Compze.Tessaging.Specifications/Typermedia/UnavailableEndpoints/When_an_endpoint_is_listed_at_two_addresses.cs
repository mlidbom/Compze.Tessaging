using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.BestEffort;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

///<summary>The Caller's registry lists one process of the Server at two addresses. The Caller is connected at the first.</summary>
public class When_an_endpoint_is_listed_at_two_addresses : ReplacedServerSpecification
{
   DeliveryRelay _first = null!;
   DeliveryRelay _second = null!;

   protected override async Task<EndpointAddress> GetDiscoveredAddressAsync(BestEffortEndpoint server)
   {
      _first = await StartRelayAsync(server);
      _second = await StartRelayAsync(server);
      return _first.Address;
   }

   [PCTForEachCaller] public async Task a_call_goes_to_the_second_once_the_process_cannot_be_reached_at_the_first()
   {
      _first.Block().EndConnections();
      var call = await StartWaitingCallAsync(navigator => navigator.GetAsync(new NumberTuery()));

      //Announced under another id, since the registry lists only one address for each.
      Discovery.Registry.AnnounceEndpointAddress(EndpointId.New(), _second.Address);
      await ReconcileUntilCompletedAsync(call);
      Server.Executed.Must().SequenceEqual([nameof(NumberTuery)]);
   }
}
