using Compze.DependencyInjection;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public class When_a_receiver_that_admitted_a_tevent_whose_reply_was_lost_returns_no_longer_subscribing_to_it : RedeployedReceiverSpecification
{
   const int PublishedTeventNumber = 1;
   const int SentTommandNumber = 2;

   int _handledBeforeRedeployment;
   readonly List<int> _handledAfterRedeployment = [];
   IReadOnlyList<DeliveryRelay.ExactlyOnceDelivery> _deliveries = [];
   NumberedExactlyOnceTevent _tevent = null!;
   NumberedExactlyOnceTommand _tommand = null!;

   protected override async Task InitializeAsyncInternal()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      await using var root = builder.Build();
      _tevent = new NumberedExactlyOnceTevent(PublishedTeventNumber);
      _tommand = new NumberedExactlyOnceTommand(SentTommandNumber);

      var originalReceiver = new SubscribedReceiver();
      var receiverEndpoint = originalReceiver.Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
      await receiverEndpoint.StartAsync();
      await using var relay = await DeliveryRelay.StartAsync(receiverEndpoint.Address!);

      using(var discovery = new ControlledEndpointDiscovery())
      {
         await using var senderEndpoint = new Sender().Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment(discovery));
         await senderEndpoint.StartAsync();
         await discovery.DiscoverAsync(senderEndpoint, new ControlledEndpointDiscovery.Peer(receiverEndpoint, typeof(AddTuery), relay.Address));
         var lostReply = relay.Interrupt(DeliveryRelay.Exchange.ExactlyOnceTessages, DeliveryRelay.ExchangePhase.Reply);
         await senderEndpoint.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(_tevent);
         await lostReply.Arrived;
         _handledBeforeRedeployment = await originalReceiver.AwaitNextCommitAsync();
         await senderEndpoint.StopAsync();
         lostReply.Drop();
      }
      await receiverEndpoint.DisposeAsync();

      var redeployed = new UnsubscribedReceiver();
      await using var redeployedReceiverEndpoint = redeployed.Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
      await redeployedReceiverEndpoint.StartAsync();
      relay.Destination = redeployedReceiverEndpoint.Address!;

      using var restartedDiscovery = new ControlledEndpointDiscovery();
      await using var restarted = new Sender().Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment(restartedDiscovery));
      await restarted.StartAsync();
      await restartedDiscovery.DiscoverAsync(restarted, new ControlledEndpointDiscovery.Peer(redeployedReceiverEndpoint, typeof(AddTuery), relay.Address));
      await restarted.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(_tommand);
      _handledAfterRedeployment.Add(await redeployed.AwaitNextCommitAsync());
      await restarted.StopAsync();
      while(redeployed.Commits.TryRead(out var handled)) _handledAfterRedeployment.Add(handled);
      _deliveries = relay.ExactlyOnceDeliveries;
   }

   DeliveryRelay.ExactlyOnceDelivery TeventDelivery => _deliveries.Single(it => it.TessageId == _tevent.Id.Value);
   IReadOnlyList<DeliveryRelay.ExactlyOnceDelivery> TommandDeliveries => [.._deliveries.Where(it => it.TessageId == _tommand.Id.Value)];

   [PCT] public void the_receiver_handled_the_tevent_before_its_redeploy() => _handledBeforeRedeployment.Must().Be(PublishedTeventNumber);

   [PCT] public void the_tommands_first_delivery_declared_the_tessage_before_the_tevent_as_its_predecessor() =>
      TommandDeliveries[0].DeclaredPredecessor.Must().Be(TeventDelivery.DeclaredPredecessor);

   [PCT] public void the_tommands_last_delivery_declared_the_tevent_as_its_predecessor() =>
      TommandDeliveries[^1].DeclaredPredecessor.Must().Be(TeventDelivery.SequenceNumber);

   [PCT] public void the_redeployed_receiver_handled_the_tommand_and_nothing_else() => _handledAfterRedeployment.Must().SequenceEqual([SentTommandNumber]);
}
