using Compze.DependencyInjection;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Microsoft.Extensions.Time.Testing;

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public class When_a_receivers_answer_to_discovery_lacks_what_the_receiver_handles : RedeployedReceiverSpecification
{
   const int TeventNumber = 1;
   int _handledTeventNumber;

   protected override async Task InitializeAsyncInternal()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      await using var root = builder.Build();
      using var discovery = new ControlledEndpointDiscovery(new FakeTimeProvider());
      await using var senderEndpoint = new Sender().Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment(discovery));
      await senderEndpoint.StartAsync();

      await using(var firstReceiverEndpoint = await StartReceiverAsync(new SubscribedReceiver()))
      {
         await discovery.ReconcileUntilCompletedAsync(discovery.DiscoverAsync(senderEndpoint, new ControlledEndpointDiscovery.Peer(firstReceiverEndpoint, typeof(AddTuery))));
         await discovery.ReconcileUntilCompletedAsync(discovery.DiscoverAsync(senderEndpoint)); //The Sender drops its connection to the receiver.
      }
      await senderEndpoint.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(new NumberedExactlyOnceTevent(TeventNumber));

      var returned = new SubscribedReceiver();
      await using var receiverEndpoint = await StartReceiverAsync(returned);
      await using var relay = await DeliveryRelay.StartAsync(receiverEndpoint.Address!);
      relay.OmittedAdvertisementPart = "HandledTessageTypes";
      discovery.Registry.AnnounceEndpointAddress(ReceiverId, relay.Address);
      await discovery.ReconcileUntilAsync(() => relay.DiscoveryQueryCount >= 3); //After a third query, the Sender has processed the first two responses.

      relay.OmittedAdvertisementPart = null;
      var handled = returned.AwaitNextCommitAsync();
      await discovery.ReconcileUntilCompletedAsync(handled);
      _handledTeventNumber = await handled;

      async Task<ExactlyOnceEndpoint> StartReceiverAsync(SubscribedReceiver declaration)
      {
         var endpoint = declaration.Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
         await endpoint.StartAsync();
         return endpoint;
      }
   }

   [PCT] public void the_receiver_handles_the_tevent_once_it_answers_correctly() => _handledTeventNumber.Must().Be(TeventNumber);
}
