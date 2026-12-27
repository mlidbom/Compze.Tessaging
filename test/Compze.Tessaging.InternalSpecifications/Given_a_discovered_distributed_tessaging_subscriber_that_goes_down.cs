using System.Collections.Concurrent;
using System.Transactions;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Hosting;
using Compze.SystemBX;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Internals.SystemBX.LinqBX;
using Compze.Threading.Tasks;
using Compze.Internals.TransactionsBX.Testing;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageBus.Exceptions;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;
using static Compze.Must.MustActions;
using Compze.Tessaging.Tests.Infrastructure.Hosting;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications;

public class Given_a_discovered_distributed_tessaging_subscriber_that_goes_down : UniversalTestBase
{
   static readonly WaitTimeout HandlerTimeout = WaitTimeout.Seconds(30);

   readonly TemporaryEndpointRegistry _registry = new();
   readonly IEndpointHost _publisherHost;
   readonly BestEffortEndpoint _publisherEndpoint;
   IEndpointHost _subscriberHost;
   BestEffortEndpoint _subscriberEndpoint = null!;

   //Shared by all instances of the subscriber. Whichever instance receives a tevent records it here, so the assertion reads one
   //sequence that spans the downtime.
   readonly IThreadGate _subscriberTeventHandlerGate = IThreadGate.NewOpen(HandlerTimeout, "subscriberBestEffortTeventHandler");
   readonly ConcurrentQueue<INumberTevent.Published> _handledSubscriberTevents = new();

   public Given_a_discovered_distributed_tessaging_subscriber_that_goes_down()
   {

      _publisherHost = EndpointHost.Production.Create(() => TestEnv.DIContainer.CreateTestingContainerBuilder(), new SpecificationRegistryEnvironment(_registry.Registry));
      _publisherEndpoint = _publisherHost.RegisterEndpoint(new PublisherEndpointDeclaration());

      _subscriberHost = CreateSubscriberHost();
   }

   IEndpointHost CreateSubscriberHost()
   {
      var host = EndpointHost.Production.Create(() => TestEnv.DIContainer.CreateTestingContainerBuilder(), new SpecificationRegistryEnvironment(_registry.Registry));
      _subscriberEndpoint = host.RegisterEndpoint(new SubscriberEndpointDeclaration(this));
      return host;
   }

   class PublisherEndpointDeclaration : BestEffortEndpointDeclaration<PublisherEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "QueueWhileDownPublisherEndpoint";
      public static EndpointId Id { get; } = new(Guid.Parse("21C2E6A4-9B0F-4C3D-8A57-3F1DE08B6C92"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();
   }

   class SubscriberEndpointDeclaration : BestEffortEndpointDeclaration<SubscriberEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "QueueWhileDownSubscriberEndpoint";
      public static EndpointId Id { get; } = new(Guid.Parse("7B7E51D5-2E1A-4E0C-9C11-6C0F5B1D2A43"));

      readonly Given_a_discovered_distributed_tessaging_subscriber_that_goes_down _specification;
      internal SubscriberEndpointDeclaration(Given_a_discovered_distributed_tessaging_subscriber_that_goes_down specification) => _specification = specification;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();

      protected override void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle) => handle
         .ForTevent((INumberTevent.Published tevent) =>
          {
             _specification._handledSubscriberTevents.Enqueue(tevent);
             _specification._subscriberTeventHandlerGate.AwaitPassThrough();
          });
   }

   protected override async Task InitializeAsyncInternal()
   {
      await _publisherHost.StartAsync().caf();
      await _subscriberHost.StartAsync().caf();
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _publisherHost.DisposeAsync().caf();
      await _subscriberHost.DisposeAsync().caf();
      _registry.Dispose();
   }

   [PCT] public async Task tevents_published_while_the_subscriber_is_down_are_delivered_in_order_when_it_returns()
   {
      await DiscoverSubscriberDeliverFirstTeventAndStopSubscriberAsync();

      2.Through(4).ForEach(PublishTransactionally);

      //The subscriber returns as a new instance, with the same EndpointId, in a new host that is equivalent to a new process. The
      //queued tevents are delivered to it.
      _subscriberHost = CreateSubscriberHost();
      await _subscriberHost.StartAsync();

      await _subscriberTeventHandlerGate.AwaitPassedThroughCountEqualToAsync(4);
      _handledSubscriberTevents.Select(it => it.SequenceNumber).SequenceEqual(1.Through(4)).Must().BeTrue();
   }

   [PCT] public async Task the_publish_that_would_exceed_10_000_queued_tevents_for_the_down_subscriber_fails_loud_naming_the_peer_and_the_bound()
   {
      await DiscoverSubscriberDeliverFirstTeventAndStopSubscriberAsync();

      _publisherEndpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWork(unitOfWork =>
      {
         var publisher = unitOfWork.Resolve<IUnitOfWorkTeventPublisher>();
         //Capacity is reserved when a tevent is published, within the transaction, so the limit is reached before anything
         //commits. These 10,000 publications fill the subscriber's queue exactly...
         2.Through(10_001).ForEach(sequenceNumber => publisher.Publish(new SequencedBestEffortTevent { SequenceNumber = sequenceNumber }));

         //...and the next publication throws an exception that names the peer and the limit. No tevent is dropped silently.
         var message = Invoking(() => publisher.Publish(new SequencedBestEffortTevent { SequenceNumber = 10_002 }))
                      .Must().Throw<BestEffortTeventQueueOverflowException>()
                      .Which.Message;
         message.Must().Contain(SubscriberEndpointDeclaration.Id.ToString());
         message.Must().Contain("10000");
      });
   }

   [PCT] public async Task a_unit_of_work_that_rolls_back_releases_the_queue_slots_its_publishes_reserved()
   {
      await DiscoverSubscriberDeliverFirstTeventAndStopSubscriberAsync();

      //A unit of work that reserves the subscriber's entire queue capacity is rolled back...
      Invoking(() => _publisherEndpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWork(unitOfWork =>
                    {
                       Transaction.Current!.FailOnPrepare();
                       var publisher = unitOfWork.Resolve<IUnitOfWorkTeventPublisher>();
                       2.Through(10_001).ForEach(sequenceNumber => publisher.Publish(new SequencedBestEffortTevent { SequenceNumber = sequenceNumber }));
                    }))
                   .Must().Throw<TransactionAbortedException>();

      //...and its reservations are released, so a new unit of work can fill the entire queue again.
      _publisherEndpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWork(unitOfWork =>
      {
         var publisher = unitOfWork.Resolve<IUnitOfWorkTeventPublisher>();
         2.Through(10_001).ForEach(sequenceNumber => publisher.Publish(new SequencedBestEffortTevent { SequenceNumber = sequenceNumber }));
      });
   }

   async Task DiscoverSubscriberDeliverFirstTeventAndStopSubscriberAsync()
   {
      await AwaitPublisherConnectionAsync();
      PublishTransactionally(sequenceNumber: 1);
      await _subscriberTeventHandlerGate.AwaitPassedThroughCountEqualToAsync(1);

      _registry.Registry.RetractEndpointAddress(SubscriberEndpointDeclaration.Id, _subscriberEndpoint.Address!);
      await AwaitPublisherDisconnectionAsync();
      await _subscriberHost.DisposeAsync();
   }

   void PublishTransactionally(int sequenceNumber) =>
      _publisherEndpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWork(unitOfWork =>
         unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(new SequencedBestEffortTevent { SequenceNumber = sequenceNumber }));

   async Task AwaitPublisherConnectionAsync() =>
      (await PublisherRouter.TryAwaitRoutingConditionAsync(() => PublisherRouter.HasLiveConnectionTo(SubscriberEndpointDeclaration.Id), PublisherRouterTimeout))
        .Must().Be(true, "the publisher's router connects to the subscriber");

   async Task AwaitPublisherDisconnectionAsync() =>
      (await PublisherRouter.TryAwaitRoutingConditionAsync(() => !PublisherRouter.HasLiveConnectionTo(SubscriberEndpointDeclaration.Id), PublisherRouterTimeout))
        .Must().Be(true, "the publisher's router drops its connection to the subscriber");

   static readonly WaitTimeout PublisherRouterTimeout = WaitTimeout.Seconds(30);

   ITessagingRouter PublisherRouter => _publisherEndpoint.ServiceLocator.Resolve<ITessagingRouter>();
}
