using Compze.Must;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce.RequiredPeers;

///<summary>The Shop knows Billing, which subscribes to numbers and arrivals. While Billing is down, the Shop publishes number 1, more arrivals than<br/>
/// the 2,100 parameters that SQL Server allows in a statement, and number 2. Billing returns in a build that subscribes to numbers only.</summary>
public class When_a_known_peer_returns_without_its_subscription_to_thousands_of_waiting_tevents : RequiredPeerSpecification
{
   const int PublishedArrivals = 2200;

   protected override async Task InitializeAsyncInternal()
   {
      await StartShopAsync();
      await Billing.StartAsync(Subscriptions.Numbers | Subscriptions.Arrivals);
      await DiscoverAsync(Billing);
      await DiscoverAsync();
      await Billing.StopAsync();
      await PublishInOneUnitOfWorkAsync([Number(1), ..Enumerable.Range(1, PublishedArrivals).Select(it => Arrival($"Guest {it}")), Number(2)]);
      await AwaitNumberedAsync(Billing);
      await Billing.StartAsync(Subscriptions.Numbers);
      await DiscoverAsync(Billing);
   }

   [PCT] public void every_tevent_that_it_no_longer_subscribes_to_is_stranded() =>
      ShopsDatabase.ReadDeliveriesTo(Billing.Id).Count(it => it.EndsWith(" stranded", StringComparison.Ordinal)).Must().Be(PublishedArrivals);

   [PCT] public async Task it_receives_the_others_and_what_is_published_since_in_order_and_nothing_else()
   {
      await PublishAsync(Number(3));
      (await Billing.NextHandledAsync(3)).Must().SequenceEqual(["number 1", "number 2", "number 3"]);
   }
}
