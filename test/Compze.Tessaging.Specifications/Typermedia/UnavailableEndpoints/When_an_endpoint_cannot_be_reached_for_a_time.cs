using Compze.Must;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.BestEffort;
using Xunit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

[Collection(nameof(LogRecordingSpecifications))]
public class When_an_endpoint_cannot_be_reached_for_a_time : ReplacedServerSpecification
{
   DeliveryRelay _relay = null!;

   protected override async Task<EndpointAddress> GetDiscoveredAddressAsync(BestEffortEndpoint server)
   {
      _relay = await StartRelayAsync(server);
      return _relay.Address;
   }

   [PCTForEachCaller] public async Task an_endpoint_logs_it_and_a_client_logs_nothing_of_it_above_debug_level()
   {
      using var log = new RecordedLog();
      _relay.Block().EndConnections();
      var call = await StartWaitingCallAsync(navigator => navigator.GetAsync(new NumberTuery()));
      var previousConnectionCount = _relay.ConnectionCountWhileBlocked;
      await ReconcileUntilAsync(() => _relay.ConnectionCountWhileBlocked > previousConnectionCount + 1); //After this, discovery has also failed to connect.
      _relay.Unblock();
      await ReconcileUntilCompletedAsync(call);

      log.GetLinesAboveDebugLevel(address: _relay.Address).Any().Must().Be(Caller is CallingEndpoint);
   }
}
