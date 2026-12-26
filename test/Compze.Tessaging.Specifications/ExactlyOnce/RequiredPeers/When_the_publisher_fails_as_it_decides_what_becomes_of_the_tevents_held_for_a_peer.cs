using Compze.Must;
using Compze.Tests.Infrastructure.Sql;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce.RequiredPeers;

public abstract class When_the_publisher_fails_as_it_decides_what_becomes_of_the_tevents_held_for_a_peer : RequiredPeerSpecification
{
   const int PublishedNumbers = 600;
   static readonly IReadOnlyList<string> Numbers = [..Enumerable.Range(1, PublishedNumbers).Select(it => $"number {it}")];

   protected abstract int FailingTransaction { get; }

   protected override async Task InitializeAsyncInternal()
   {
      await StartShopAsync(Billing);
      await PublishInUnitOfWorkAsync([..Enumerable.Range(1, PublishedNumbers - 1).Select(Number), Arrival("Ada"), Number(PublishedNumbers)]);
      await AwaitDeliveriesNumberedAsync(Billing); //Waits, because a numbering round that ran after the discovery of Billing would itself decide what becomes of the tevents that it reads.
      await Billing.StartAsync(Subscriptions.Numbers);
      var transactions = 0;
      await StopOnDatabaseFailureAsync(sql => IsLastStatementOfTransaction(sql) && ++transactions == FailingTransaction,
                                       () =>
                                       {
                                          Announce(Billing);
                                          return Task.CompletedTask;
                                       });

      static bool IsLastStatementOfTransaction(string sql) => sql.Contains("DELETE", StringComparison.Ordinal) && sql.Contains("OutboxHeldTevents", StringComparison.Ordinal);
   }

   long CountHeldTevents() => ShopDatabase.CountRowsByTableSuffix("OutboxHeldTevents");

   public class in_the_first_transaction : When_the_publisher_fails_as_it_decides_what_becomes_of_the_tevents_held_for_a_peer
   {
      protected override int FailingTransaction => 1;

      [PCT] public void every_tevent_is_still_held() => CountHeldTevents().Must().Be(PublishedNumbers + 1L);

      [PCT] public async Task the_peer_receives_every_number_in_order_and_nothing_else_once_the_publisher_has_restarted_and_discovered_it()
      {
         await StartShopAsync(Billing);
         await DiscoverAsync(Billing);
         await PublishAsync(Number(PublishedNumbers + 1));
         (await Billing.AwaitNextHandledAsync(PublishedNumbers + 1)).Must().SequenceEqual([..Numbers, $"number {PublishedNumbers + 1}"]);
      }

      [PCT] public async Task the_peer_receives_what_it_subscribes_to_if_it_returns_in_another_build()
      {
         await StartShopAsync(Billing);
         await Billing.StartAsync(Subscriptions.Arrivals);
         await DiscoverAsync(Billing);
         await PublishAsync(Arrival("Grace"));
         (await Billing.AwaitNextHandledAsync(2)).Must().SequenceEqual(["Ada arrived", "Grace arrived"]);
      }
   }

   public class in_the_second_transaction : When_the_publisher_fails_as_it_decides_what_becomes_of_the_tevents_held_for_a_peer
   {
      protected override int FailingTransaction => 2;

      [PCT] public void those_that_the_first_did_not_decide_on_are_still_held() => CountHeldTevents().Must().Be(PublishedNumbers + 1L - 500L);

      [PCT] public async Task the_peer_receives_every_number_in_order_and_nothing_else_once_the_publisher_has_restarted_and_discovered_it()
      {
         await StartShopAsync(Billing);
         await DiscoverAsync(Billing);
         await PublishAsync(Number(PublishedNumbers + 1));
         (await Billing.AwaitNextHandledAsync(PublishedNumbers + 1)).Must().SequenceEqual([..Numbers, $"number {PublishedNumbers + 1}"]);
         CountHeldTevents().Must().Be(0L);
      }
   }
}
