using Compze.DependencyInjection;
using Compze.Must;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;

using static Compze.Must.MustActions;

namespace Compze.Tessaging.IntegrationSpecifications.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;

[LongRunning]
public class Tommand_receiver_binding_tests : EndpointHostTestBase
{
   [PCT] public async Task A_tommand_sent_while_the_known_handler_endpoint_is_down_is_delivered_when_the_handler_returns()
   {
      //The Backend discovered the Remote endpoint, which handles the tommand's type, when the host started. The host is rebuilt
      //without it, so the handler is now down.
      await Host.DisposeAsync();
      await StartBackendOnlyHostAsync();

      //The send succeeds inside the caller's unit of work, bound to the known Remote endpoint.
      await BackendEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new RemoteExactlyOnceTommand());

      await Host.DisposeWithoutAwaitingTessagesInFlightAsync(); //The tommand is undelivered, so a wait until no tessages are in flight would last until the handler returns.
      await StartHostAsync();

      await RemoteExactlyOnceTommandHandlerThreadGate.AwaitPassedThroughCountEqualToAsync(1, timeout: WaitTimeout.Seconds(15));
   }

   [PCT] public async Task A_tommand_bound_to_its_known_receiver_waits_for_that_endpoint_and_never_delivers_to_a_successor_while_new_sends_follow_the_live_successor()
   {
      await Host.DisposeAsync();
      await StartBackendOnlyHostAsync();

      //Bound to the known Remote endpoint. The delivery stream from the Backend to Remote is what guarantees that the tommand is
      //delivered exactly once and in order.
      await BackendEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new RemoteExactlyOnceTommand());

      //A successor starts while the Remote endpoint is still down. It is an endpoint with a new identity that advertises the same
      //tommand type.
      await Host.DisposeWithoutAwaitingTessagesInFlightAsync();
      await StartHostWithBackendAndRemoteSuccessorAsync();

      //The bound tommand must not enter another endpoint's stream: the successor never receives it...
      (await RemoteSuccessorTommandHandlerThreadGate.TryAwaitPassedThroughCountEqualToAsync(1, WaitTimeout.Seconds(2))).Must().BeFalse();

      //...but a new tommand binds to the live handler, the successor, and is delivered to it...
      await BackendEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new RemoteExactlyOnceTommand());
      await RemoteSuccessorTommandHandlerThreadGate.AwaitPassedThroughCountEqualToAsync(1, timeout: WaitTimeout.Seconds(15));

      //...and the waiting tommand is delivered to the Remote endpoint when that returns.
      await Host.DisposeWithoutAwaitingTessagesInFlightAsync();
      await StartHostAsync();
      await RemoteExactlyOnceTommandHandlerThreadGate.AwaitPassedThroughCountEqualToAsync(1, timeout: WaitTimeout.Seconds(15));
   }

   [PCT] public async Task Sending_a_tommand_while_multiple_known_peers_advertise_its_type_and_none_is_live_fails_after_the_timeout_naming_the_type()
   {
      //The Backend discovered the Remote endpoint at the initial start; discovering a successor leaves two known peers advertising the type.
      await Host.DisposeAsync();
      await StartHostWithBackendAndRemoteSuccessorAsync();

      //Neither of them is live, so nothing shows which one is current, and a tommand that was bound to the wrong one would be
      //stranded. The send waits for one of them to connect until the Backend's handler-availability timeout has expired, and then
      //throws.
      await Host.DisposeAsync();
      await StartBackendOnlyHostAsync();

      var message = (await InvokingAsync(async () => await BackendEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new RemoteExactlyOnceTommand()))
                   .Must().ThrowAsync<Exception>()).Which.Message;

      message.Must().Contain(nameof(RemoteExactlyOnceTommand));
      message.Must().Contain("More than one known peer");
      message.Must().Contain("handler-availability timeout");
   }

   [PCT] public async Task Sending_a_tommand_whose_type_neither_a_known_peer_nor_the_endpoint_itself_handles_fails_after_the_timeout_naming_the_type()
   {
      //The send waits for the first contact with an endpoint that handles the type until the Backend's handler-availability
      //timeout has expired, and then throws.
      var message = (await InvokingAsync(async () => await BackendEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new UnhandledExactlyOnceTommand()))
                   .Must().ThrowAsync<Exception>()).Which.Message;

      message.Must().Contain(nameof(UnhandledExactlyOnceTommand));
      message.Must().Contain("neither this endpoint's own handlers nor any known peer's advertisement");
      message.Must().Contain("handler-availability timeout");
   }
}
