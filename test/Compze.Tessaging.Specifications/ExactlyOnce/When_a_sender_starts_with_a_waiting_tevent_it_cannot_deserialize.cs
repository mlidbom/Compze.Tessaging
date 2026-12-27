using System.Threading.Channels;
using System.Transactions;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.TransactionsBX;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Administration;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public class When_a_sender_starts_with_a_waiting_tevent_it_cannot_deserialize : UniversalTestBase
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(30);
   const int PublishedTeventNumber = 1;

   TessageId _teventId = null!;
   TessageId _failedTessageId = null!;
   int _handledTeventNumber;

   protected override async Task InitializeAsyncInternal()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      await using var root = builder.Build();

      //The Sender discovers the Receiver and records its subscription. It publishes only after the Receiver has gone down.
      var originalReceiver = new ReceiverDeclaration();
      var receiverEndpoint = originalReceiver.Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
      await receiverEndpoint.StartAsync();
      using(var discovery = new ControlledEndpointDiscovery())
      {
         await using var senderEndpoint = new Sender().Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment(discovery));
         await senderEndpoint.StartAsync();
         await discovery.DiscoverAsync(senderEndpoint, new ControlledEndpointDiscovery.Peer(receiverEndpoint, typeof(AddTuery)));
         await receiverEndpoint.DisposeAsync();
         var tevent = NumberedExactlyOnceTevent.CreateWithFirstDeserializationFailure(PublishedTeventNumber);
         _teventId = tevent.Id;
         await senderEndpoint.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(tevent);
         await senderEndpoint.StopAsync();
      }

      var receiver = new ReceiverDeclaration();
      await using var restartedReceiverEndpoint = receiver.Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
      await restartedReceiverEndpoint.StartAsync();
      using var restartedDiscovery = new ControlledEndpointDiscovery();
      await using var restarted = new Sender().Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment(restartedDiscovery));
      await restarted.StartAsync();
      await restartedDiscovery.DiscoverAsync(restarted, new ControlledEndpointDiscovery.Peer(restartedReceiverEndpoint, typeof(AddTuery)));
      _failedTessageId = await receiver.AwaitNextFailedTessageIdAsync();
      var administration = restartedReceiverEndpoint.ServiceLocator.Resolve<ITessagingAdministration>().Navigator;
      var failedTevent = (await administration.GetAsync(EndpointAdministration.FailedTessages)).FailedTessages.Single();
      await administration.PostAsync(failedTevent.Retry._assert().NotNull());
      _handledTeventNumber = await receiver.AwaitNextCommitAsync();
   }

   [PCT] public void the_receiver_received_the_tevent_and_marked_it_failed_at_its_first_handling_attempt() => _failedTessageId.Must().Be(_teventId);
   [PCT] public void the_receiver_handled_the_tevent_once_it_was_retried() => _handledTeventNumber.Must().Be(PublishedTeventNumber);

   sealed class Sender : ExactlyOnceEndpointDeclaration<Sender>, IEndpointIdentity
   {
      public static string Name => "SenderOfABacklog";
      public static EndpointId Id { get; } = new(Guid.Parse("6f7d2c1a-9b3e-4a58-8d21-0e4c7b9a5f36"));
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingSpecificationTypeMappings();
   }

   sealed class ReceiverDeclaration : ExactlyOnceEndpointDeclaration<ReceiverDeclaration>, IEndpointIdentity
   {
      public static string Name => "ReceiverOfABacklog";
      public static EndpointId Id { get; } = new(Guid.Parse("c2a9e4b7-3d18-4f6c-a05e-7b1d9e3c2f84"));

      readonly Channel<int> _commits = Channel.CreateUnbounded<int>();
      readonly Channel<TessageId> _failedTessageIds = Channel.CreateUnbounded<TessageId>();
      internal Task<int> AwaitNextCommitAsync() => _commits.Reader.ReadAsync().AsTask().WaitAsync(TestTimeout);
      internal Task<TessageId> AwaitNextFailedTessageIdAsync() => _failedTessageIds.Reader.ReadAsync().AsTask().WaitAsync(TestTimeout);
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingSpecificationTypeMappings();
      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle.ForTuery((AddTuery it) => new NumberResource { Value = it.Left + it.Right });
      protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle) =>
         handle.ForTevent((INumberTevent.Published it, IUnitOfWorkResolver _) => Transaction.Current!.OnCommittedSuccessfully(() => _commits.Writer.TryWrite(it.Number)));

      protected override void ObserveAdministrationTevents(IAdministrationTeventObservationRegistrar observe) => observe
         .ForTevent((ITessageMarkedFailed marked, IScopeResolver _) =>
          {
             _failedTessageIds.Writer.TryWrite(marked.TessageId);
             return Task.CompletedTask;
          });
   }
}
