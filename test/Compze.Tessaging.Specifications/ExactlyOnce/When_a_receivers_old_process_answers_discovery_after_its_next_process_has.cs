using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Microsoft.Extensions.Time.Testing;

namespace Compze.Tessaging.Specifications.ExactlyOnce;

///<summary>The Sender asks a receiver's process which endpoint it is, and the answer is held up. Meanwhile the receiver is redeployed, subscribing to a type of tevent that it<br/>
/// didn't before. The Sender discovers the new process, and publishes such a tevent. Before it is delivered, the old process's answer arrives, while the registry still<br/>
/// lists the old process too.</summary>
///<remarks>Were the old answer used, the Sender would record that the receiver doesn't subscribe to the tevent, and strand it: it would never be delivered.</remarks>
public abstract class When_a_receivers_old_process_answers_discovery_after_its_next_process_has : RedeployedReceiverSpecification
{
   const int TeventNumber = 1;
   int _handled;

   ///<summary>Where the Sender finds the receiver's next process, whose address the relay gets only once that process listens.</summary>
   readonly DeliveryRelay _nextRelay = DeliveryRelay.StartWithoutDestination();
   readonly FakeTimeProvider _registryClock = new();
   ControlledEndpointDiscovery? _discovery;

   ///<summary>Has the Sender ask the old process, and returns its answer, which has arrived at <paramref name="oldRelay"/> and is held there.</summary>
   private protected virtual async Task<DeliveryRelay.Interruption> AskOldProcessAsync(DeliveryRelay oldRelay)
   {
      var oldAnswer = oldRelay.Interrupt(DeliveryRelay.Exchange.Advertisement, DeliveryRelay.At.Reply);
      //Announced under another id, since the registry lists only one address for each. So it lists the old process and the next one at the same time.
      _discovery!.Registry.AnnounceEndpointAddress(EndpointId.New(), oldRelay.Address);
      await oldAnswer.Arrived;
      return oldAnswer;
   }

   protected override async Task InitializeAsyncInternal()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      await using var root = builder.Build();
      using var discovery = _discovery = new ControlledEndpointDiscovery(_registryClock);
      await using var sending = new Sender().Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment(discovery));
      await sending.StartAsync();

      var oldReceiving = new UnsubscribedReceiver().Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
      await oldReceiving.StartAsync();
      await using var oldRelay = await DeliveryRelay.StartAsync(oldReceiving.Address!);
      var oldAnswer = await AskOldProcessAsync(oldRelay);
      await oldReceiving.DisposeAsync();

      var redeployed = new SubscribedReceiver();
      await using var receiving = redeployed.Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
      await receiving.StartAsync();
      _nextRelay.Destination = receiving.Address!;
      await discovery.DiscoverAsync(sending, new ControlledEndpointDiscovery.Peer(receiving, typeof(AddTuery), _nextRelay.Address));

      var delivery = _nextRelay.Interrupt(DeliveryRelay.Exchange.ExactlyOnceTessages, DeliveryRelay.At.Request);
      await sending.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(new NumberedExactlyOnceTevent(TeventNumber));
      await delivery.Arrived;

      //The Sender asks the old address again only once it has used its old answer, or rejected it.
      var askedAgain = oldRelay.Interrupt(DeliveryRelay.Exchange.Advertisement, DeliveryRelay.At.Request);
      oldAnswer.Forward();
      await AdvanceRegistryClockUntilCompletedAsync(askedAgain.Arrived);
      delivery.Drop(); //The Sender delivers it again, unless it has stranded it.
      _handled = await redeployed.NextCommitAsync();
   }

   async Task AdvanceRegistryClockUntilCompletedAsync(Task task)
   {
      while(!task.IsCompleted)
      {
         _registryClock.Advance(TimeSpan.FromSeconds(1));
         await Task.Delay(TimeSpan.FromMilliseconds(10));
      }
      await task;
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _nextRelay.DisposeAsync();
      await base.DisposeAsyncInternal();
   }

   public class and_the_old_process_was_asked_first : When_a_receivers_old_process_answers_discovery_after_its_next_process_has
   {
      [PCT] public void the_receivers_next_process_still_handles_a_tevent_that_only_it_subscribes_to() => _handled.Must().Be(TeventNumber);
   }

   ///<summary>The registry listed the address of the next process before it listened there, as a registry of fixed addresses does. So the question to it waited.</summary>
   public class and_the_next_process_was_asked_first : When_a_receivers_old_process_answers_discovery_after_its_next_process_has
   {
      private protected override async Task<DeliveryRelay.Interruption> AskOldProcessAsync(DeliveryRelay oldRelay)
      {
         _discovery!.Registry.AnnounceEndpointAddress(ReceiverId, _nextRelay.Address);
         await _nextRelay.Connected;
         return await base.AskOldProcessAsync(oldRelay);
      }

      [PCT] public void the_receivers_next_process_still_handles_a_tevent_that_only_it_subscribes_to() => _handled.Must().Be(TeventNumber);
   }
}
