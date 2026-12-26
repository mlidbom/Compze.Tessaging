using Compze.DependencyInjection;
using Compze.Must;
using Compze.Tessaging.Peers;
using Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;

namespace Compze.Tessaging.IntegrationSpecifications.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;

[LongRunning]
public class Tevent_delivery_to_peers_that_are_down_tests : EndpointHostTestBase
{
   [PCT] public async Task A_tevent_published_while_a_known_subscriber_is_down_is_delivered_when_the_subscriber_returns()
   {
      //The Backend discovered the Remote endpoint when the host started. The host is rebuilt without Remote, so the subscriber is
      //now down.
      await Host.DisposeAsync();
      await StartBackendOnlyHostAsync();

      //The Backend's peer registry loaded Remote and its subscriptions from the Backend's database.
      BackendKnownPeers.Peers.Select(peer => peer.Id).Must().Contain(RemoteEndpointDeclaration.Id);

      //Publishes IPaymentTevent.Received exactly-once while Remote, which subscribes to it, is down.
      await Navigator.PostAsync(ReceivePaymentTommand.Create());

      await Host.DisposeWithoutAwaitingTessagesInFlightAsync(); //The tevent is undelivered, so a wait until no tessages are in flight would last until Remote returns.
      await StartHostAsync();

      await RemoteExactlyOnceTeventHandlerThreadGate.AwaitPassedThroughCountEqualToAsync(1, timeout: WaitTimeout.Seconds(15));
   }

   IKnownPeers BackendKnownPeers => BackendEndpoint.ServiceLocator.Resolve<IKnownPeers>();
}
