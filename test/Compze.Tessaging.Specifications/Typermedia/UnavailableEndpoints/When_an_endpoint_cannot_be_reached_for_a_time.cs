using Compze.Internals.Logging;
using Compze.Internals.Logging.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.BestEffort;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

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
      using var log = ILogRecorder.Start(LogLevel.Info);
      await CallUntilEndpointCanBeReachedAgainAsync();

      log.Lines.Must(it => it.Any(line => HasAddress(line, _relay.Address)) == (Caller is CallingEndpoint));
   }

   [PCTForEachCaller] public async Task the_log_line_of_a_failed_connection_has_the_exception_and_is_a_warning_of_an_endpoint_and_a_debug_message_of_a_client()
   {
      using var log = ILogRecorder.Start(LogLevel.Debug);
      await CallUntilEndpointCanBeReachedAgainAsync();

      var line = log.Lines.First(it => it.RenderedMessage.StartsWith($"Connecting to registered endpoint address {_relay.Address.Uri} failed", StringComparison.Ordinal));
      line.Level.Must().Be(Caller is CallingEndpoint ? LogLevel.Warning : LogLevel.Debug);
      line.Exception.Must().NotBeNull();
   }
}
