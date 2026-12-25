using Compze.Must;
using Compze.Tessaging.Specifications.Administration.RemovedTypes;
using Compze.Tests.Infrastructure.Sql;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce.RequiredPeers;

public class Given_a_publisher_restarted_in_a_build_whose_tevent_type_has_lost_an_interface : RequiredPeerSpecification
{
   protected override async Task InitializeAsyncInternal()
   {
      await StartShopAsync(Billing, Shipping);
      await PublishAsync(new AnnouncedVisit { Name = "Ada" }, Number(1));
      await AwaitDeliveriesNumberedAsync(Billing);
      await AwaitDeliveriesNumberedAsync(Shipping);

      await StartShopAsync(MergedTeventMappings.BuildMerged(), Billing, Shipping);
      await Billing.StartAsync(Subscriptions.Numbers | Subscriptions.Arrivals);
      await Shipping.StartAsync(Subscriptions.Numbers);
      await DiscoverAsync(Billing, Shipping);
   }

   [PCT] public async Task the_tevent_is_stranded_for_the_peer_that_subscribes_to_the_interface_which_receives_the_rest()
   {
      (await Billing.AwaitNextHandledAsync(1)).Must().SequenceEqual(["number 1"]);
      await AwaitDeliveriesRemainingAfterCleanupAsync(Billing, "1 stranded", "2 received");
   }

   [PCT] public async Task the_tevent_is_deleted_for_the_peer_that_never_subscribed_to_it_which_receives_the_rest()
   {
      (await Shipping.AwaitNextHandledAsync(1)).Must().SequenceEqual(["number 1"]);
      await AwaitDeliveriesRemainingAfterCleanupAsync(Shipping, "2 received");
   }

   [PCT] public void nothing_is_held_any_more() => ShopDatabase.CountRowsByTableSuffix("OutboxHeldTevents").Must().Be(0L);
}
