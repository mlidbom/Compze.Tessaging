using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure.Clock;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Microsoft.Extensions.Time.Testing;

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public abstract class When_a_receivers_old_process_answers_discovery_after_its_next_process_has : RedeployedReceiverSpecification
{
   const int TeventNumber = 1;
   int _handledTeventNumber;

   readonly DeliveryRelay _nextRelay = DeliveryRelay.StartWithoutDestination();
   ControlledEndpointDiscovery _discovery = null!;

   private protected virtual async Task<DeliveryRelay.Interruption> HoldOldProcessAdvertisementReplyAsync(DeliveryRelay oldRelay)
   {
      var oldReply = oldRelay.Interrupt(DeliveryRelay.Exchange.Advertisement, DeliveryRelay.ExchangePhase.Reply);
      //Announced under another id, because the registry lists only one address for each id. So the registry lists the old process
      //and the next one at the same time.
      _discovery.Registry.AnnounceEndpointAddress(EndpointId.New(), oldRelay.Address);
      await _discovery.ReconcileUntilCompletedAsync(oldReply.Arrived);
      return oldReply;
   }

   protected override async Task InitializeAsyncInternal()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      await using var root = builder.Build();
      using var discovery = _discovery = new ControlledEndpointDiscovery(new FakeTimeProvider());
      await using var senderEndpoint = new Sender().Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment(discovery));
      await senderEndpoint.StartAsync();

      using var oldReceiverClock = new RunningFakeTimeProvider();
      var oldReceiverEndpoint = new UnsubscribedReceiver { Clock = oldReceiverClock }.Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
      await oldReceiverEndpoint.StartAsync();
      await using var oldRelay = await DeliveryRelay.StartAsync(oldReceiverEndpoint.Address!);
      var oldReply = await HoldOldProcessAdvertisementReplyAsync(oldRelay);
      await oldReceiverClock.AdvanceUntilCompletedAsync(oldReceiverEndpoint.StopAsync(), step: TimeSpan.FromSeconds(5)); //The step is the time that the stop waits for the Sender to get the response that is held.
      await oldReceiverEndpoint.DisposeAsync();

      var redeployed = new SubscribedReceiver();
      await using var receiverEndpoint = redeployed.Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
      await receiverEndpoint.StartAsync();
      _nextRelay.Destination = receiverEndpoint.Address!;
      await discovery.ReconcileUntilCompletedAsync(discovery.DiscoverAsync(senderEndpoint, new ControlledEndpointDiscovery.Peer(receiverEndpoint, typeof(AddTuery), _nextRelay.Address)));

      var delivery = _nextRelay.Interrupt(DeliveryRelay.Exchange.ExactlyOnceTessages, DeliveryRelay.ExchangePhase.Request);
      await senderEndpoint.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(new NumberedExactlyOnceTevent(TeventNumber));
      await delivery.Arrived;

      //The Sender queries the old address again only after it has used or rejected the old response. The query can be sent only
      //if something listens at the address, but it is held by the relay.
      oldRelay.Destination = receiverEndpoint.Address!;
      var repeatedQuery = oldRelay.Interrupt(DeliveryRelay.Exchange.Advertisement, DeliveryRelay.ExchangePhase.Request);
      oldReply.Forward();
      await discovery.ReconcileUntilCompletedAsync(repeatedQuery.Arrived);
      delivery.Drop(); //The Sender delivers it again, unless it has stranded it.
      _handledTeventNumber = await redeployed.AwaitNextCommitAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _nextRelay.DisposeAsync();
      await base.DisposeAsyncInternal();
   }

   public class and_the_old_process_was_asked_first : When_a_receivers_old_process_answers_discovery_after_its_next_process_has
   {
      [PCT] public void the_receivers_next_process_still_handles_a_tevent_that_only_it_subscribes_to() => _handledTeventNumber.Must().Be(TeventNumber);
   }

   public class and_the_next_process_was_asked_first : When_a_receivers_old_process_answers_discovery_after_its_next_process_has
   {
      private protected override async Task<DeliveryRelay.Interruption> HoldOldProcessAdvertisementReplyAsync(DeliveryRelay oldRelay)
      {
         _discovery.Registry.AnnounceEndpointAddress(ReceiverId, _nextRelay.Address);
         await _discovery.ReconcileUntilCompletedAsync(_nextRelay.Connected);
         return await base.HoldOldProcessAdvertisementReplyAsync(oldRelay);
      }

      [PCT] public void the_receivers_next_process_still_handles_a_tevent_that_only_it_subscribes_to() => _handledTeventNumber.Must().Be(TeventNumber);
   }
}
