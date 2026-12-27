using Compze.DependencyInjection;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure.Clock;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public abstract class When_a_receiver_stops_while_a_delivery_or_its_acknowledgement_is_on_its_way : RedeployedReceiverSpecification
{
   static readonly TimeSpan ClientCloseTimeout = TimeSpan.FromSeconds(5);
   static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(30);

   readonly DeliveryRelay.ExchangePhase _heldPhase;
   readonly NumberedExactlyOnceTevent _heldTevent = new(1);
   readonly NumberedExactlyOnceTevent _nextTevent = new(2);
   readonly List<int> _handledByStoppedProcess = [];
   readonly List<int> _handledBySuccessor = [];
   IReadOnlyList<DeliveryRelay.ExactlyOnceDelivery> _deliveries = [];

   private protected When_a_receiver_stops_while_a_delivery_or_its_acknowledgement_is_on_its_way(DeliveryRelay.ExchangePhase heldPhase) => _heldPhase = heldPhase;

   protected override async Task InitializeAsyncInternal()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      await using var root = builder.Build();
      using var receiverClock = new RunningFakeTimeProvider();
      using var discovery = new ControlledEndpointDiscovery();

      var stopped = new SubscribedReceiver { Clock = receiverClock };
      var receiverEndpoint = stopped.Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
      await receiverEndpoint.StartAsync();
      await using var relay = await DeliveryRelay.StartAsync(receiverEndpoint.Address!);
      await using var senderEndpoint = new Sender().Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment(discovery));
      await senderEndpoint.StartAsync();
      await discovery.DiscoverAsync(senderEndpoint, new ControlledEndpointDiscovery.Peer(receiverEndpoint, typeof(AddTuery), relay.Address));

      var interruption = relay.Interrupt(DeliveryRelay.Exchange.ExactlyOnceTessages, _heldPhase);
      await PublishAsync(_heldTevent);
      await interruption.Arrived;
      var clientCloseTimerCreation = receiverClock.AwaitTimerCreationAsync(ClientCloseTimeout);
      var stopTask = receiverEndpoint.StopAsync();
      await clientCloseTimerCreation.WaitAsync(WaitTimeout);
      interruption.Forward();
      await stopTask.WaitAsync(WaitTimeout);
      await receiverEndpoint.DisposeAsync();
      while(stopped.Commits.TryRead(out var handled)) _handledByStoppedProcess.Add(handled);

      var successor = new SubscribedReceiver();
      await using var successorEndpoint = successor.Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
      await successorEndpoint.StartAsync();
      relay.Destination = successorEndpoint.Address!;
      await PublishAsync(_nextTevent);
      do _handledBySuccessor.Add(await successor.AwaitNextCommitAsync());
      while(_handledBySuccessor[^1] != _nextTevent.Number);
      await senderEndpoint.StopAsync();
      await successorEndpoint.StopAsync();
      while(successor.Commits.TryRead(out var handled)) _handledBySuccessor.Add(handled);
      _deliveries = relay.ExactlyOnceDeliveries;

      Task PublishAsync(NumberedExactlyOnceTevent tevent) => senderEndpoint.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(tevent);
   }

   IReadOnlyList<DeliveryRelay.ExactlyOnceDelivery> GetDeliveries(NumberedExactlyOnceTevent tevent) => [.._deliveries.Where(it => it.TessageId == tevent.Id.Value)];

   public class and_the_delivery_was_held() : When_a_receiver_stops_while_a_delivery_or_its_acknowledgement_is_on_its_way(DeliveryRelay.ExchangePhase.Request)
   {
      [PCT] public void the_stopped_process_handled_nothing() => _handledByStoppedProcess.Must().BeEmpty();
      [PCT] public void the_next_process_handled_both_tevents_once_in_order() => _handledBySuccessor.Must().SequenceEqual([1, 2]);

      [PCT] public void every_delivery_of_the_held_tevent_had_the_same_position_in_the_stream() =>
         GetDeliveries(_heldTevent).Select(it => (it.SequenceNumber, it.DeclaredPredecessor)).Distinct().Count().Must().Be(1);
   }

   public class and_the_acknowledgement_was_held() : When_a_receiver_stops_while_a_delivery_or_its_acknowledgement_is_on_its_way(DeliveryRelay.ExchangePhase.Reply)
   {
      [PCT] public void the_stopped_process_handled_the_tevent_and_the_next_process_the_other_one()
      {
         _handledByStoppedProcess.Must().SequenceEqual([1]);
         _handledBySuccessor.Must().SequenceEqual([2]);
      }

      [PCT] public void the_sender_got_the_acknowledgement_and_delivered_the_tevent_only_once() => GetDeliveries(_heldTevent).Count.Must().Be(1);
   }
}
