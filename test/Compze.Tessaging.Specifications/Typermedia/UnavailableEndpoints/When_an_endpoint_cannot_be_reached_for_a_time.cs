using Compze.Internals.Logging;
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

   async Task CallUntilEndpointCanBeReachedAgainAsync()
   {
      _relay.Block().EndConnections();
      var call = await StartWaitingCallAsync(navigator => navigator.GetAsync(new NumberTuery()));
      var previousConnectionCount = _relay.ConnectionCountWhileBlocked;
      await ReconcileUntilAsync(() => _relay.ConnectionCountWhileBlocked > previousConnectionCount + 1); //After this, discovery has also failed to connect.
      _relay.Unblock();
      await ReconcileUntilCompletedAsync(call);
   }

   [PCTForEachCaller] public async Task an_endpoint_logs_it_and_a_client_logs_nothing_of_it_above_debug_level()
   {
      using var log = new RecordedLog();
      await CallUntilEndpointCanBeReachedAgainAsync();

      log.GetLinesAboveDebugLevel(address: _relay.Address).Any().Must().Be(Caller is CallingEndpoint);
   }

   [PCTForEachCaller] public async Task the_log_line_of_a_failed_connection_has_the_exception_and_is_a_warning_of_an_endpoint_and_a_debug_message_of_a_client()
   {
      using var log = new RecordedLog();
      await CallUntilEndpointCanBeReachedAgainAsync();

      var line = log.GetLines($"Connecting to registered endpoint address {_relay.Address.Uri} failed").First();
      line.Level.Must().Be(Caller is CallingEndpoint ? LogLevel.Warning : LogLevel.Debug);
      line.Exception.Must().NotBeNull();
   }
}
