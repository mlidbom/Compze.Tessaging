using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.Sql;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce.RequiredPeers;

public abstract class When_a_known_peer_is_discovered_while_the_outbox_numbers_what_is_stored_for_it : RequiredPeerSpecification
{
   static readonly TimeSpan BlockedTimeout = TimeSpan.FromSeconds(30);

   protected abstract IReadOnlyList<Peer> RequiredPeers { get; }

   protected override async Task InitializeAsyncInternal()
   {
      await StartShopAsync(RequiredPeers);
      await Billing.StartAsync(Subscriptions.Numbers);
      await DiscoverAsync(Billing);
      await DiscoverAsync();
      await Billing.StopAsync();
      await PublishAsync(Number(1));
      await AwaitDeliveriesNumberedAsync(Billing);
      await StartShopAsync(RequiredPeers);
      await Billing.StartAsync(Subscriptions.Numbers | Subscriptions.Arrivals);
   }

   Task<ServerDatabaseCommandBlocker> HoldNextNumberingRoundAsync() =>
      ServerDatabaseCommandBlocker.BlockNextCommandAsync(ShopDatabase, sql => sql.Contains("SET LastAssignedSequenceNumber = @LastAssigned", StringComparison.Ordinal));

   public class in_an_endpoint_that_requires_nobody : When_a_known_peer_is_discovered_while_the_outbox_numbers_what_is_stored_for_it
   {
      protected override IReadOnlyList<Peer> RequiredPeers => [];

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await using var round = await HoldNextNumberingRoundAsync();
         await PublishAsync(Number(2));
         await round.AwaitBlockedAsync(BlockedTimeout);
         await DiscoverAsync(Billing);
         (await Billing.AwaitNextHandledAsync(1)).Must().SequenceEqual(["number 1"]); //This shows that the stream has loaded its backlog. Tevent 2 had no sequence number then.
      }

      [PCT] public async Task the_peer_receives_what_the_round_numbered_and_what_is_published_since()
      {
         await PublishAsync(Number(3));
         (await Billing.AwaitNextHandledAsync(2)).Must().SequenceEqual(["number 2", "number 3"]);
      }
   }

   public class in_an_endpoint_that_requires_the_peer_and_holds_a_tevent_for_it : When_a_known_peer_is_discovered_while_the_outbox_numbers_what_is_stored_for_it
   {
      protected override IReadOnlyList<Peer> RequiredPeers => [Billing];

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await using(var round = await HoldNextNumberingRoundAsync())
         {
            await PublishInUnitOfWorkAsync(Number(2), Arrival("Ada"));
            await round.AwaitBlockedAsync(BlockedTimeout);
            Announce(Billing);
            await ShopDatabase.AwaitLockWaitersAsync(TestEnv.SqlLayer == SqlLayer.MySql ? 1 : 2, BlockedTimeout); //MySQL doesn't list the numbering round, because the round waits for another kind of lock.
         }
         await DiscoverAsync(Billing);
      }

      [PCT] public async Task the_peer_receives_everything_in_order()
      {
         await PublishAsync(Number(3));
         (await Billing.AwaitNextHandledAsync(4)).Must().SequenceEqual(["number 1", "number 2", "Ada arrived", "number 3"]);
      }
   }
}
