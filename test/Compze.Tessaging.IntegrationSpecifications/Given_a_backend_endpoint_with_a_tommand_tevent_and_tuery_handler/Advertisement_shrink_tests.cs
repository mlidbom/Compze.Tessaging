using Compze.Must;
using Compze.DependencyInjection;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;

namespace Compze.Tessaging.IntegrationSpecifications.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;

[LongRunning]
public class Advertisement_shrink_tests : EndpointHostTestBase
{
   [PCT] public async Task A_tevent_published_while_its_subscriber_is_down_is_not_delivered_when_the_subscriber_returns_having_renounced_its_subscription_while_the_retained_tommand_is()
   {
      //The Backend discovered the Remote endpoint when the host started. The host is rebuilt without it, so the subscriber is now
      //down.
      await Host.DisposeAsync();
      await StartBackendOnlyHostAsync();

      //Published while Remote is down. Its subscription is known, so the outbox stores the tevent for it.
      await Navigator.PostAsync(ReceivePaymentTommand.Create());
      //Bound to the known Remote endpoint when it is sent. This tommand is the control: it proves that undelivered tessages are
      //delivered when Remote returns.
      await BackendEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new RemoteExactlyOnceTommand());

      await Host.DisposeWithoutAwaitingTessagesInFlightAsync(); //Both tessages are undelivered, so a wait until no tessages are in flight would last until Remote returns.
      await StartHostWithoutRemoteTeventSubscriptionsAsync();

      //The retained tommand is delivered...
      await RemoteExactlyOnceTommandHandlerThreadGate.AwaitPassedThroughCountEqualToAsync(1, timeout: WaitTimeout.Seconds(15));
      //...but the tevent is not delivered, because the advertisement of the returned endpoint no longer contains the
      //subscription.
      (await RemoteExactlyOnceTeventHandlerThreadGate.TryAwaitPassedThroughCountEqualToAsync(1, WaitTimeout.Seconds(2))).Must().BeFalse();
   }

   [PCT] public async Task A_tommand_bound_to_a_down_handler_that_returns_no_longer_handling_its_type_is_not_delivered_to_it_while_its_retained_tevent_subscriptions_are()
   {
      //The Backend discovered the Remote endpoint, which handles the tommand's type, when the host started. The host is rebuilt
      //without it, so the handler is now down.
      await Host.DisposeAsync();
      await StartBackendOnlyHostAsync();

      //Bound to the known Remote endpoint when it is sent, because that is the only known handler of the type.
      await BackendEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new RemoteExactlyOnceTommand());
      //Published while Remote is down. Remote retains this subscription, so the tevent must be delivered when it returns. It is
      //the control: it proves that undelivered tessages are delivered then.
      await Navigator.PostAsync(ReceivePaymentTommand.Create());

      await Host.DisposeWithoutAwaitingTessagesInFlightAsync(); //Both tessages are undelivered, so a wait until no tessages are in flight would last until Remote returns.
      await StartHostWithoutRemoteTommandHandlerAsync();

      //The tevent of the retained subscription is delivered...
      await RemoteExactlyOnceTeventHandlerThreadGate.AwaitPassedThroughCountEqualToAsync(1, timeout: WaitTimeout.Seconds(15));
      //...but the tommand is not delivered. The advertisement of the returned endpoint no longer contains its type, so the
      //tommand is stranded. If it were delivered, its handling would fail, and disposing the host would throw.
      (await RemoteExactlyOnceTommandHandlerThreadGate.TryAwaitPassedThroughCountEqualToAsync(1, WaitTimeout.Seconds(2))).Must().BeFalse();
   }
}
