using Compze.Must;
using Compze.Tests.Infrastructure.Sql;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce.RequiredPeers;

///<summary>The Shop knows Billing, which subscribes to numbers and arrivals. While Billing is down, the Shop publishes number 1, 600 arrivals and<br/>
/// number 2. Billing returns in a build that subscribes to numbers only. The Shop strands the arrivals, at most 500 in a statement, and its database<br/>
/// rolls back the transaction at the second statement, as a deadlock victim.</summary>
public class When_the_database_picks_the_stranding_of_what_a_peer_no_longer_subscribes_to_as_a_deadlock_victim : RequiredPeerSpecification
{
   const int PublishedArrivals = 600;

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
      var strandingStatements = 0;
      using var deadlock = await InjectedDatabaseCommandFailure.InjectDeadlockOnNextCommandAsync(ShopsDatabase, sql => sql.Contains("SET IsStranded", StringComparison.Ordinal) && ++strandingStatements >= 2);
      await DiscoverAsync(Billing);
      deadlock.Retried.IsCompletedSuccessfully.Must().BeTrue();
   }

   [PCT] public void every_tevent_that_it_no_longer_subscribes_to_is_stranded() =>
      ShopsDatabase.ReadDeliveriesTo(Billing.Id).Count(it => it.EndsWith(" stranded", StringComparison.Ordinal)).Must().Be(PublishedArrivals);

   [PCT] public async Task it_receives_the_others_and_what_is_published_since_in_order_and_nothing_else()
   {
      await PublishAsync(Number(3));
      (await Billing.NextHandledAsync(3)).Must().SequenceEqual(["number 1", "number 2", "number 3"]);
   }
}
