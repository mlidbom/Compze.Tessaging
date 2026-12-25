using Compze.Internals.Sql.Common.Commands;
using Compze.Must;
using Compze.Tests.Infrastructure.Sql;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce.RequiredPeers;

public abstract class When_what_is_held_for_a_peer_is_deleted_with_the_documented_sql : RequiredPeerSpecification
{
   protected abstract IReadOnlyList<string> DocumentedSql { get; }

   protected override async Task InitializeAsyncInternal()
   {
      await StartShopAsync(Billing, Shipping);
      await PublishAsync(Number(1), Arrival("Ada"));
      await AwaitDeliveriesNumberedAsync(Billing);
      await AwaitDeliveriesNumberedAsync(Shipping);
      await StopShopAsync();
      Execute(DocumentedSql);

      await StartShopAsync(Billing, Shipping);
      await PublishAsync(Number(2));
      await Billing.StartAsync(Subscriptions.Numbers);
      await Shipping.StartAsync(Subscriptions.Numbers);
      await DiscoverAsync(Billing, Shipping);
   }

   void Execute(IReadOnlyList<string> statements)
   {
      using var connection = ShopDatabase.OpenConnection();
      foreach(var statement in statements)
      {
         using var command = connection.CreateCommand();
         command.SetCommandText(statement).ExecuteNonQuery();
      }
   }

   public class for_one_of_two_peers : When_what_is_held_for_a_peer_is_deleted_with_the_documented_sql
   {
      protected override IReadOnlyList<string> DocumentedSql =>
      [
         $"""
          DELETE FROM E1_OutboxTessageDispatching
          WHERE EXISTS (SELECT 1 FROM E1_OutboxHeldTevents h
                        WHERE h.EndpointId = '{Billing.Id.Value}'
                          AND h.EndpointId = E1_OutboxTessageDispatching.EndpointId
                          AND h.TessageId = E1_OutboxTessageDispatching.TessageId)
          """,
         $"DELETE FROM E1_OutboxHeldTevents WHERE EndpointId = '{Billing.Id.Value}'",
         "DELETE FROM E1_OutboxTessages WHERE NOT EXISTS (SELECT 1 FROM E1_OutboxTessageDispatching d WHERE d.TessageId = E1_OutboxTessages.TessageId)"
      ];

      [PCT] public async Task that_peer_receives_what_is_published_since() => (await Billing.AwaitNextHandledAsync(1)).Must().SequenceEqual(["number 2"]);
      [PCT] public async Task the_other_peer_receives_everything_it_subscribes_to() => (await Shipping.AwaitNextHandledAsync(2)).Must().SequenceEqual(["number 1", "number 2"]);
   }

   public class for_every_peer : When_what_is_held_for_a_peer_is_deleted_with_the_documented_sql
   {
      protected override IReadOnlyList<string> DocumentedSql =>
      [
         """
         DELETE FROM E1_OutboxTessageDispatching
         WHERE EXISTS (SELECT 1 FROM E1_OutboxHeldTevents h
                       WHERE h.EndpointId = E1_OutboxTessageDispatching.EndpointId
                         AND h.TessageId = E1_OutboxTessageDispatching.TessageId)
         """,
         "DELETE FROM E1_OutboxHeldTevents",
         "DELETE FROM E1_OutboxTessages WHERE NOT EXISTS (SELECT 1 FROM E1_OutboxTessageDispatching d WHERE d.TessageId = E1_OutboxTessages.TessageId)"
      ];

      [PCT] public async Task one_peer_receives_what_is_published_since() => (await Billing.AwaitNextHandledAsync(1)).Must().SequenceEqual(["number 2"]);
      [PCT] public async Task the_other_receives_what_is_published_since() => (await Shipping.AwaitNextHandledAsync(1)).Must().SequenceEqual(["number 2"]);

      [PCT] public async Task the_outbox_stores_nothing_but_the_last_tevent_they_received()
      {
         await Billing.AwaitNextHandledAsync(1);
         await Shipping.AwaitNextHandledAsync(1);
         await AwaitDeliveriesRemainingAfterCleanupAsync(Billing, "3 received");
         await AwaitDeliveriesRemainingAfterCleanupAsync(Shipping, "3 received");
         ShopDatabase.CountRowsByTableSuffix("OutboxTessages").Must().Be(1L);
      }
   }
}
