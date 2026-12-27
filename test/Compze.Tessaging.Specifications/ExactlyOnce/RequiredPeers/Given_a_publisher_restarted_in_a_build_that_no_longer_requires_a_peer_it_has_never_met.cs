using Compze.Must;
using Compze.Tests.Infrastructure.Sql;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce.RequiredPeers;

public class Given_a_publisher_restarted_in_a_build_that_no_longer_requires_a_peer_it_has_never_met : RequiredPeerSpecification
{
   protected override async Task InitializeAsyncInternal()
   {
      await StartShopAsync(Billing);
      await PublishAsync(Number(1), Arrival("Ada"), Number(2));
      await AwaitDeliveriesNumberedAsync(Billing);

      await StartShopAsync();
      await PublishAsync(Number(3));
      await Billing.StartAsync(Subscriptions.Numbers);
      await DiscoverAsync(Billing);
      await PublishAsync(Number(4));
   }

   [PCT] public async Task the_peer_receives_what_the_first_build_stored_for_it_and_what_is_published_from_its_discovery_on() =>
      (await Billing.AwaitNextHandledAsync(3)).Must().SequenceEqual(["number 1", "number 2", "number 4"]);

   [PCT] public async Task the_outbox_stores_nothing_but_the_last_tevent_it_received()
   {
      await Billing.AwaitNextHandledAsync(3);
      await AwaitDeliveriesRemainingAfterCleanupAsync(Billing, "4 received");
      ShopDatabase.CountRowsByTableSuffix("OutboxTessages").Must().Be(1L);
      ShopDatabase.CountRowsByTableSuffix("OutboxHeldTevents").Must().Be(0L);
   }
}
