using Compze.Must;
using Compze.Tests.Infrastructure.Clock;
using Compze.Tests.Infrastructure.Sql;
using Compze.Tests.Infrastructure.XUnit;

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public class When_a_database_process_lock_keepalive_is_blocked() : ExactlyOnceSenderAndReceiverSpecification(null, new RunningFakeTimeProvider())
{
   static readonly TimeSpan KeepaliveInterval = TimeSpan.FromSeconds(30);

   [PCT] public async Task an_orderly_stop_interrupts_its_ping_and_a_lost_connection_under_a_live_endpoint_still_stops_it_fatally()
   {
      await StartHostAsync();
      await using var releasing = await ServerDatabaseCommandBlocker.BlockNextCommandAsync(SendersDatabase, sql => sql == "SELECT 1");
      await using var losing = await ServerDatabaseCommandBlocker.BlockNextCommandAsync(ReceiversDatabase, sql => sql == "SELECT 1");
      EndpointClock.Advance(KeepaliveInterval);
      var timeout = TimeSpan.FromSeconds(15);
      await Task.WhenAll(releasing.AwaitBlockedAsync(timeout), losing.AwaitBlockedAsync(timeout));

      await Sender.StopAsync(new CancellationToken(canceled: true)).WaitAsync(TimeSpan.FromSeconds(10));
      Sender.Stopped.IsCompletedSuccessfully.Must().BeTrue();
      await losing.DisconnectBlockedSessionAsync();
      var lost = await AwaitFatalReceiverStopAsync(TimeSpan.FromSeconds(15));
      lost.ToString().Must().Contain("database session holding the process lock");
      //The receiver's Stopped task reported the lost session, and the specification awaited it, so disposing the host doesn't throw it.
      ((await DisposeHostWithoutAwaitingTessagesInFlightAsync())?.ToString()).Must().BeNull();
   }
}
