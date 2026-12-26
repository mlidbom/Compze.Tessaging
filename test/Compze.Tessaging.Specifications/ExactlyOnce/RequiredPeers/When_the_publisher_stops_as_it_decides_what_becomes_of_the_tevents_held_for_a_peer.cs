using Compze.Must;
using Compze.Tests.Infrastructure.Sql;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce.RequiredPeers;

public abstract class When_the_publisher_stops_as_it_decides_what_becomes_of_the_tevents_held_for_a_peer : RequiredPeerSpecification
{
   static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

   Task _stop = Task.CompletedTask;

   protected abstract bool ShouldDatabaseServerBlock(string sql);

   protected override async Task InitializeAsyncInternal()
   {
      await StartShopAsync(Billing);
      await PublishAsync(Number(1), Arrival("Ada"), Number(2));
      await AwaitDeliveriesNumberedAsync(Billing); //Waits, because a numbering round that ran after the discovery of Billing would itself decide what becomes of the tevents that it reads.
      await Billing.StartAsync(Subscriptions.Numbers);
      await using var blocked = await ServerDatabaseCommandBlocker.BlockNextCommandAsync(ShopDatabase, ShouldDatabaseServerBlock);
      Announce(Billing);
      await blocked.AwaitBlockedAsync(Timeout);
      _stop = Shop.StopAsync().WaitAsync(Timeout);
      await _stop.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
   }

   long CountHeldTevents() => ShopDatabase.CountRowsByTableSuffix("OutboxHeldTevents");

   async Task<IReadOnlyList<string>> RestartPublisherAndAwaitTessagesHandledByPeerAsync()
   {
      await StartShopAsync(Billing);
      await DiscoverAsync(Billing);
      await PublishAsync(Number(3));
      return await Billing.AwaitNextHandledAsync(3);
   }

   public class while_the_database_server_holds_the_deletion_of_the_one_that_the_peer_does_not_subscribe_to : When_the_publisher_stops_as_it_decides_what_becomes_of_the_tevents_held_for_a_peer
   {
      protected override bool ShouldDatabaseServerBlock(string sql) => sql.Contains("DELETE", StringComparison.Ordinal) && sql.Contains("OutboxTessageDispatching", StringComparison.Ordinal);

      [PCT] public async Task the_stop_completes_without_a_failure_while_the_server_still_holds_the_deletion() => await _stop;

      [PCT] public void every_tevent_is_still_held() => CountHeldTevents().Must().Be(3L);

      [PCT] public async Task the_peer_receives_every_number_in_order_and_nothing_else_once_the_publisher_has_restarted_and_discovered_it() =>
         (await RestartPublisherAndAwaitTessagesHandledByPeerAsync()).Must().SequenceEqual(["number 1", "number 2", "number 3"]);
   }

   public class while_the_database_server_holds_the_last_statement_of_the_transaction : When_the_publisher_stops_as_it_decides_what_becomes_of_the_tevents_held_for_a_peer
   {
      protected override bool ShouldDatabaseServerBlock(string sql) => sql.Contains("DELETE", StringComparison.Ordinal) && sql.Contains("OutboxHeldTevents", StringComparison.Ordinal);

      [PCT] public async Task the_stop_completes_without_a_failure_while_the_server_still_holds_the_statement() => await _stop;

      [PCT] public void every_tevent_is_still_held() => CountHeldTevents().Must().Be(3L);

      [PCT] public async Task the_peer_receives_every_number_in_order_and_nothing_else_once_the_publisher_has_restarted_and_discovered_it() =>
         (await RestartPublisherAndAwaitTessagesHandledByPeerAsync()).Must().SequenceEqual(["number 1", "number 2", "number 3"]);
   }
}
