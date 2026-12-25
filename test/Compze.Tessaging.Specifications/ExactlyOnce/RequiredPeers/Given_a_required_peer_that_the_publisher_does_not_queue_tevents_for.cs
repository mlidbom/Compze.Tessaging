using Compze.Must;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce.RequiredPeers;

public class Given_a_required_peer_that_the_publisher_does_not_queue_tevents_for : RequiredPeerSpecification
{
   protected override void DeclareShop(ExactlyOnceEndpointBuilder shop) => shop.DoNotQueueTeventsFor(Billing.Id);

   protected override async Task InitializeAsyncInternal()
   {
      await StartShopAsync(Billing);
      await PublishAsync(Number(1), Count(1));
   }

   public class when_it_is_discovered_and_both_kinds_are_published : Given_a_required_peer_that_the_publisher_does_not_queue_tevents_for
   {
      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await Billing.StartAsync(Subscriptions.Numbers | Subscriptions.Counts);
         await DiscoverAsync(Billing);
         await PublishAsync(Number(2), Count(2));
      }

      [PCT] public async Task it_receives_every_exactly_once_tevent() => (await Billing.AwaitNextHandledAsync(2)).Must().SequenceEqual(["number 1", "number 2"]);
      [PCT] public async Task it_receives_only_the_best_effort_tevent_published_since() => (await Billing.AwaitNextHandledBestEffortTeventsAsync(1)).Must().SequenceEqual(["count 2"]);

      public class and_it_is_away_as_the_publisher_restarts_and_publishes_and_returns_in_a_build_that_subscribes_to_arrivals_too : when_it_is_discovered_and_both_kinds_are_published
      {
         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            await Billing.AwaitNextHandledAsync(2);
            await Billing.AwaitNextHandledBestEffortTeventsAsync(1);
            await StopShopAsync();
            await Billing.StopAsync();

            await StartShopAsync(Billing);
            await PublishAsync(Arrival("Ada"), Count(3), Number(3));
            await Billing.StartAsync(Subscriptions.Numbers | Subscriptions.Arrivals | Subscriptions.Counts);
            await DiscoverAsync(Billing);
            await PublishAsync(Count(4));
         }

         [PCT] public async Task it_receives_every_exactly_once_tevent_that_it_subscribes_to_now() => (await Billing.AwaitNextHandledAsync(2)).Must().SequenceEqual(["Ada arrived", "number 3"]);
         [PCT] public async Task it_receives_only_the_best_effort_tevent_published_since_it_returned() => (await Billing.AwaitNextHandledBestEffortTeventsAsync(1)).Must().SequenceEqual(["count 4"]);
      }
   }

   public class declared_in_the_other_order : RequiredPeerSpecification
   {
      protected override void DeclareShop(ExactlyOnceEndpointBuilder shop) => shop.DoNotQueueTeventsFor(Billing.Id).RequirePeers(Billing.Id);

      protected override async Task InitializeAsyncInternal()
      {
         await StartShopAsync();
         await PublishAsync(Number(1), Count(1));
         await Billing.StartAsync(Subscriptions.Numbers | Subscriptions.Counts);
         await DiscoverAsync(Billing);
         await PublishAsync(Count(2));
      }

      [PCT] public async Task the_peer_receives_the_exactly_once_tevent() => (await Billing.AwaitNextHandledAsync(1)).Must().SequenceEqual(["number 1"]);
      [PCT] public async Task the_peer_receives_only_the_best_effort_tevent_published_since() => (await Billing.AwaitNextHandledBestEffortTeventsAsync(1)).Must().SequenceEqual(["count 2"]);
   }
}
