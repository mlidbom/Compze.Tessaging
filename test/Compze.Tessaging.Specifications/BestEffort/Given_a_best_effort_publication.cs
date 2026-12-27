using System.Threading.Channels;
using System.Transactions;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageBus.Exceptions;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Tasks;
using Compze.Threading.Testing;
using static Compze.Must.MustActions;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Specifications.BestEffort;

public partial class Given_a_best_effort_publication
{
   [PCT] public async Task a_detached_opt_out_subscriber_gets_no_copy_even_if_it_returns_before_commit()
   {
      using var discovery = new ControlledEndpointDiscovery();
      var subscriber = new OptOutSubscriber();
      await using var subscriberEndpoint = subscriber.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment());
      var declaration = new Publisher();
      await using var publisherEndpoint = declaration.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment(discovery));
      await subscriberEndpoint.StartAsync();
      await publisherEndpoint.StartAsync();
      await discovery.DiscoverAsync(publisherEndpoint, new ControlledEndpointDiscovery.Peer(subscriberEndpoint, typeof(NumberTuery)));

      var independent = publisherEndpoint.ServiceLocator.Resolve<IIndependentTeventPublisher>();
      await independent.PublishAsync(new CountedPublication { Number = 1 });
      (await subscriber.AwaitNextAsync()).Must().Be(1);
      await discovery.DiscoverAsync(publisherEndpoint);

      var detached = new CountedPublication { Number = 2 };
      await publisherEndpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWorkAsync(async work =>
      {
         await work.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(detached);
         await discovery.DiscoverAsync(publisherEndpoint, new ControlledEndpointDiscovery.Peer(subscriberEndpoint, typeof(NumberTuery)));
      });
      detached.PayloadReads.Must().Be(0);
      declaration.LocalPublications.Must().Be(2);

      var attached = new CountedPublication { Number = 3 };
      await publisherEndpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWorkAsync(async work =>
      {
         await work.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(attached);
         await discovery.DiscoverAsync(publisherEndpoint);
      });
      attached.PayloadReads.Must().Be(1);
      await discovery.DiscoverAsync(publisherEndpoint, new ControlledEndpointDiscovery.Peer(subscriberEndpoint, typeof(NumberTuery)));
      await independent.PublishAsync(new CountedPublication { Number = 4 });
      (await subscriber.AwaitNextAsync()).Must().Be(4);
   }

   [PCT] public async Task required_and_known_subscribers_share_one_serialization()
   {
      using var discovery = new ControlledEndpointDiscovery();
      var first = new OrdinarySubscriber();
      var second = new OptOutSubscriber();
      await using var ordinary = first.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment());
      await using var optOut = second.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment());
      await using var publisherEndpoint = new Publisher(requireOrdinarySubscriber: true).Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment(discovery));
      await publisherEndpoint.StartAsync();
      var publisher = publisherEndpoint.ServiceLocator.Resolve<IIndependentTeventPublisher>();
      Publish(1);
      await ordinary.StartAsync();
      await optOut.StartAsync();
      await discovery.DiscoverAsync(publisherEndpoint, new(ordinary, typeof(AddTuery)), new(optOut, typeof(NumberTuery)));
      (await first.AwaitNextAsync()).Must().Be(1);
      Publish(2);
      (await first.AwaitNextAsync()).Must().Be(2);
      (await second.AwaitNextAsync()).Must().Be(2);
      await discovery.DiscoverAsync(publisherEndpoint);
      await publisherEndpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWorkAsync(async work =>
      {
         var publication = new CountedPublication { Number = 3 };
         await work.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(publication);
         publication.PayloadReads.Must().Be(1);
         await discovery.DiscoverAsync(publisherEndpoint, new(ordinary, typeof(AddTuery)), new(optOut, typeof(NumberTuery)));
      });
      (await first.AwaitNextAsync()).Must().Be(3);
      Publish(4);
      (await second.AwaitNextAsync()).Must().Be(4);

      void Publish(int number)
      {
         var publication = new CountedPublication { Number = number };
         publisher.Publish(publication);
         publication.PayloadReads.Must().Be(1);
      }
   }

   [PCT] public async Task a_serialization_failure_and_rollback_release_every_reservation()
   {
      using var discovery = new ControlledEndpointDiscovery();
      var ordinary = new OrdinarySubscriber();
      var optOut = new OptOutSubscriber();
      await using var first = optOut.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment());
      await using var second = ordinary.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment());
      await using var publisherEndpoint = new Publisher().Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment(discovery));
      await first.StartAsync();
      await second.StartAsync();
      await publisherEndpoint.StartAsync();
      await discovery.DiscoverAsync(publisherEndpoint, new ControlledEndpointDiscovery.Peer(first, typeof(NumberTuery)));
      await discovery.DiscoverAsync(publisherEndpoint, new(first, typeof(NumberTuery)), new(second, typeof(AddTuery)));
      await discovery.DiscoverAsync(publisherEndpoint, new ControlledEndpointDiscovery.Peer(first, typeof(NumberTuery)));

      var scopes = publisherEndpoint.ServiceLocator.Resolve<IScopeFactory>();
      var failure = Xunit.Assert.ThrowsAny<Exception>(() => scopes.ExecuteUnitOfWork(work =>
         work.Resolve<IUnitOfWorkTeventPublisher>().Publish(new CountedPublication { FailSerialization = true })));
      failure.ToString().Must().Contain("The publication cannot be serialized.");

      await publisherEndpoint.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(new CountedPublication { Number = 1 });
      (await optOut.AwaitNextAsync()).Must().Be(1);
      await InvokingAsync(() => scopes.ExecuteUnitOfWorkAsync(async work =>
      {
         var publisher = work.Resolve<IUnitOfWorkTeventPublisher>();
         for(var index = 0; index < 9_999; index++) await publisher.PublishAsync(new CountedPublication());
         var overflow = new CountedPublication();
         Invoking(() => publisher.Publish(overflow)).Must().Throw<BestEffortTeventQueueOverflowException>().Which.Message.Must().Contain(OrdinarySubscriber.Id.ToString());
         overflow.PayloadReads.Must().Be(0);
         await discovery.DiscoverAsync(publisherEndpoint, new(first, typeof(NumberTuery)), new(second, typeof(AddTuery)));
         (await ordinary.AwaitNextAsync()).Must().Be(1);
         await publisher.PublishAsync(new CountedPublication());
         throw new PublicationRollbackException();
      })).Must().ThrowAsync<PublicationRollbackException>();

      Invoking(() => scopes.ExecuteUnitOfWork(work =>
      {
         var publisher = work.Resolve<IUnitOfWorkTeventPublisher>();
         for(var index = 0; index < 10_000; index++) publisher.Publish(new CountedPublication());
         throw new PublicationRollbackException();
      })).Must().Throw<PublicationRollbackException>();
      await publisherEndpoint.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(new CountedPublication { Number = 2 });
      (await ordinary.AwaitNextAsync()).Must().Be(2);
      (await optOut.AwaitNextAsync()).Must().Be(2);
   }

   [PCT] public async Task a_subscriber_receives_the_tevents_of_units_of_work_in_the_order_they_committed_also_when_the_first_is_slow_to_complete()
   {
      using var discovery = new ControlledEndpointDiscovery();
      var subscriber = new OrdinarySubscriber();
      await using var subscriberEndpoint = subscriber.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment());
      await using var publisherEndpoint = new Publisher().Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment(discovery));
      await subscriberEndpoint.StartAsync();
      await publisherEndpoint.StartAsync();
      await discovery.DiscoverAsync(publisherEndpoint, new ControlledEndpointDiscovery.Peer(subscriberEndpoint, typeof(AddTuery)));

      var scopes = publisherEndpoint.ServiceLocator.Resolve<IScopeFactory>();
      var firstCompletionGate = IThreadGate.NewClosed(WaitTimeout.Seconds(30), "AsTheFirstUnitOfWorkCompletes");
      var first = Task.RunOnDedicatedThreadAsync(() => scopes.ExecuteUnitOfWork(work =>
      {
         //Registered before the publish, so that it runs before the handler that the endpoint registers for the transaction's
         //completion.
         Transaction.Current!.TransactionCompleted += (_, _) => firstCompletionGate.AwaitPassThrough();
         work.Resolve<IUnitOfWorkTeventPublisher>().Publish(new CountedPublication { Number = 1 });
      }));
      try
      {
         await firstCompletionGate.AwaitQueueLengthEqualToAsync(1);
         scopes.ExecuteUnitOfWork(work => work.Resolve<IUnitOfWorkTeventPublisher>().Publish(new CountedPublication { Number = 2 }));
      }
      finally { firstCompletionGate.Open(); }
      await first;

      (await subscriber.AwaitNextAsync()).Must().Be(1);
      (await subscriber.AwaitNextAsync()).Must().Be(2);
   }

   sealed class PublicationRollbackException : Exception;

   sealed class Publisher(bool requireOrdinarySubscriber = false) : BestEffortEndpointDeclaration<Publisher>, IEndpointIdentity
   {
      readonly IReadOnlyList<EndpointId> _requiredPeers = requireOrdinarySubscriber ? [OrdinarySubscriber.Id] : [];
      public static string Name => nameof(Publisher);
      public static EndpointId Id { get; } = new(Guid.Parse("5644ba17-f158-4229-962b-517a23c50d53"));
      protected override IReadOnlyList<EndpointId> RequiredPeers => _requiredPeers;

      protected override IReadOnlyList<EndpointId> UnqueuedPeers => [OptOutSubscriber.Id];
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingSpecificationTypeMappings();
      internal int LocalPublications { get; private set; }
      protected override void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle) =>
         handle.ForTevent((ICountTevent.Published _) => LocalPublications++);
   }

   abstract class Subscriber<TIdentity> : BestEffortEndpointDeclaration<TIdentity> where TIdentity : IEndpointIdentity
   {
      readonly Channel<int> _received = Channel.CreateUnbounded<int>();
      internal Task<int> AwaitNextAsync() => _received.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30));
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingSpecificationTypeMappings();
      protected override void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle) =>
         handle.ForTevent((ICountTevent.Published it) => { _received.Writer.TryWrite(it.Number); });
   }

   sealed class OrdinarySubscriber : Subscriber<OrdinarySubscriber>, IEndpointIdentity
   {
      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle.ForTuery((AddTuery it) => new NumberResource { Value = it.Left + it.Right });
      public static string Name => nameof(OrdinarySubscriber);
      public static EndpointId Id { get; } = new(Guid.Parse("41e3e32e-63f7-4616-b827-35477b97930e"));
   }

   sealed class OptOutSubscriber : Subscriber<OptOutSubscriber>, IEndpointIdentity
   {
      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle.ForTuery((NumberTuery _) => new NumberResource());
      public static string Name => nameof(OptOutSubscriber);
      public static EndpointId Id { get; } = new(Guid.Parse("88bd9864-c568-490f-8bbb-ebd9133b70e2"));
   }
}
