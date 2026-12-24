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

///<summary>The Sender publishes a tevent that a receiver subscribes to, while the receiver is down. When the receiver is back, its first answers to discovery lack what it handles, as<br/>
/// those of a process with a bug would. Then it answers correctly.</summary>
///<remarks>Were the missing part taken for "handles nothing", the Sender would strand the tevent, and never deliver it.</remarks>
public class When_a_receivers_answer_to_discovery_lacks_what_the_receiver_handles : RedeployedReceiverSpecification
{
   const int TeventNumber = 1;
   int _handled;

   protected override async Task InitializeAsyncInternal()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      await using var root = builder.Build();
      using var discovery = new ControlledEndpointDiscovery(new FakeTimeProvider());
      await using var sending = new Sender().Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment(discovery));
      await sending.StartAsync();

      await using(var firstReceiving = await StartReceiverAsync(new SubscribedReceiver()))
      {
         await discovery.ReconcileUntilCompletedAsync(discovery.DiscoverAsync(sending, new ControlledEndpointDiscovery.Peer(firstReceiving, typeof(AddTuery))));
         await discovery.ReconcileUntilCompletedAsync(discovery.DiscoverAsync(sending)); //The Sender drops its connection to the receiver.
      }
      await sending.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(new NumberedExactlyOnceTevent(TeventNumber));

      var returned = new SubscribedReceiver();
      await using var receiving = await StartReceiverAsync(returned);
      await using var relay = await DeliveryRelay.StartAsync(receiving.Address!);
      relay.PartMissingFromAnswers = "HandledTessageTypes";
      discovery.Registry.AnnounceEndpointAddress(ReceiverId, relay.Address);
      await discovery.ReconcileUntilAsync(() => relay.DiscoveryQuestions >= 3); //So the Sender has used the first two answers.

      relay.PartMissingFromAnswers = null;
      var handled = returned.NextCommitAsync();
      await discovery.ReconcileUntilCompletedAsync(handled);
      _handled = await handled;

      async Task<ExactlyOnceEndpoint> StartReceiverAsync(SubscribedReceiver declaration)
      {
         var endpoint = declaration.Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
         await endpoint.StartAsync();
         return endpoint;
      }
   }

   [PCT] public void the_receiver_handles_the_tevent_once_it_answers_correctly() => _handled.Must().Be(TeventNumber);
}
