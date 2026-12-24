using Compze.DependencyInjection;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure.Clock;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce;

///<summary>A relay between the Sender and a receiver holds the delivery of an exactly-once tevent, or its acknowledgement, while the receiver stops.<br/>
/// The relay lets it go on when the receiver has finished everything else, and waits only for its callers to close their connections. Then the<br/>
/// receiver's next process starts, and the Sender publishes another tevent.</summary>
public abstract class When_a_receiver_stops_while_a_delivery_or_its_acknowledgement_is_on_its_way : RedeployedReceiverSpecification
{
   static readonly TimeSpan ClientCloseTimeout = TimeSpan.FromSeconds(5);
   static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(30);

   readonly DeliveryRelay.At _held;
   readonly NumberedExactlyOnceTevent _heldTevent = new(1);
   readonly NumberedExactlyOnceTevent _nextTevent = new(2);
   readonly List<int> _handledByTheStoppedProcess = [];
   readonly List<int> _handledByTheNextProcess = [];
   IReadOnlyList<DeliveryRelay.ExactlyOnceDelivery> _deliveries = [];

   private protected When_a_receiver_stops_while_a_delivery_or_its_acknowledgement_is_on_its_way(DeliveryRelay.At held) => _held = held;

   protected override async Task InitializeAsyncInternal()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      await using var root = builder.Build();
      using var receiversClock = new RunningFakeTimeProvider();
      using var discovery = new ControlledEndpointDiscovery();

      var stopped = new SubscribedReceiver { Clock = receiversClock };
      await using var receiving = stopped.Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
      await receiving.StartAsync();
      await using var relay = await DeliveryRelay.StartAsync(receiving.Address!);
      await using var sending = new Sender().Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment(discovery));
      await sending.StartAsync();
      await discovery.DiscoverAsync(sending, new ControlledEndpointDiscovery.Peer(receiving, typeof(AddTuery), relay.Address));

      var interruption = relay.Interrupt(DeliveryRelay.Exchange.ExactlyOnceTessages, _held);
      await PublishAsync(_heldTevent);
      await interruption.Arrived;
      var waitingForCallers = receiversClock.AwaitTimerCreationAsync(ClientCloseTimeout);
      var stopping = receiving.StopAsync();
      await waitingForCallers.WaitAsync(WaitTimeout);
      interruption.Forward();
      await stopping.WaitAsync(WaitTimeout);
      await receiving.DisposeAsync();
      while(stopped.Commits.TryRead(out var handled)) _handledByTheStoppedProcess.Add(handled);

      var next = new SubscribedReceiver();
      await using var nextReceiving = next.Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
      await nextReceiving.StartAsync();
      relay.Destination = nextReceiving.Address!;
      await PublishAsync(_nextTevent);
      do _handledByTheNextProcess.Add(await next.NextCommitAsync());
      while(_handledByTheNextProcess[^1] != _nextTevent.Number);
      await sending.StopAsync();
      await nextReceiving.StopAsync();
      while(next.Commits.TryRead(out var handled)) _handledByTheNextProcess.Add(handled);
      _deliveries = relay.ExactlyOnceDeliveries;

      Task PublishAsync(NumberedExactlyOnceTevent tevent) => sending.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(tevent);
   }

   IReadOnlyList<DeliveryRelay.ExactlyOnceDelivery> DeliveriesOf(NumberedExactlyOnceTevent tevent) => [.._deliveries.Where(it => it.TessageId == tevent.Id.Value)];

   public class and_the_delivery_was_held() : When_a_receiver_stops_while_a_delivery_or_its_acknowledgement_is_on_its_way(DeliveryRelay.At.Request)
   {
      [PCT] public void the_stopped_process_handled_nothing() => _handledByTheStoppedProcess.Must().BeEmpty();
      [PCT] public void the_next_process_handled_both_tevents_once_in_order() => _handledByTheNextProcess.Must().SequenceEqual([1, 2]);

      [PCT] public void every_delivery_of_the_held_tevent_had_the_same_position_in_the_stream() =>
         DeliveriesOf(_heldTevent).Select(it => (it.SequenceNumber, it.DeclaredPredecessor)).Distinct().Count().Must().Be(1);
   }

   public class and_the_acknowledgement_was_held() : When_a_receiver_stops_while_a_delivery_or_its_acknowledgement_is_on_its_way(DeliveryRelay.At.Reply)
   {
      [PCT] public void the_stopped_process_handled_the_tevent_and_the_next_process_the_other_one()
      {
         _handledByTheStoppedProcess.Must().SequenceEqual([1]);
         _handledByTheNextProcess.Must().SequenceEqual([2]);
      }

      [PCT] public void the_sender_got_the_acknowledgement_and_delivered_the_tevent_only_once() => DeliveriesOf(_heldTevent).Count.Must().Be(1);
   }
}
