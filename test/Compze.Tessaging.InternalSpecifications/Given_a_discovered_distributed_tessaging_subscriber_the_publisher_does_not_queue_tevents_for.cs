using System.Collections.Concurrent;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Hosting;
using Compze.SystemBX;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Internals.SystemBX.LinqBX;
using Compze.Threading.Tasks;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;
using Compze.Tessaging.Tests.Infrastructure.Hosting;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications;

public class Given_a_discovered_distributed_tessaging_subscriber_the_publisher_does_not_queue_tevents_for : UniversalTestBase
{
   static readonly WaitTimeout HandlerTimeout = WaitTimeout.Seconds(30);

   readonly TemporaryEndpointRegistry _registry = new();
   readonly IEndpointHost _publisherHost;
   readonly BestEffortEndpoint _publisherEndpoint;
   IEndpointHost _subscriberHost;
   BestEffortEndpoint _subscriberEndpoint = null!;

   readonly IThreadGate _subscriberTeventHandlerGate = IThreadGate.NewOpen(HandlerTimeout, "notQueuedForSubscriberBestEffortTeventHandler");
   readonly ConcurrentQueue<INumberTevent.Published> _handledSubscriberTevents = new();

   public Given_a_discovered_distributed_tessaging_subscriber_the_publisher_does_not_queue_tevents_for()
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
      public static string Name => "NoQueueingPublisherEndpoint";
      public static EndpointId Id { get; } = new(Guid.Parse("E47B06D2-3C95-48A1-BF60-27D8C41E95B0"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();

      protected override IReadOnlyList<EndpointId> UnqueuedPeers => [SubscriberEndpointDeclaration.Id];
   }

   class SubscriberEndpointDeclaration : BestEffortEndpointDeclaration<SubscriberEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "NoQueueingSubscriberEndpoint";
      public static EndpointId Id { get; } = new(Guid.Parse("5A92C4E1-7F3B-4D08-B6C5-90E12A8D47F3"));

      readonly Given_a_discovered_distributed_tessaging_subscriber_the_publisher_does_not_queue_tevents_for _specification;
      internal SubscriberEndpointDeclaration(Given_a_discovered_distributed_tessaging_subscriber_the_publisher_does_not_queue_tevents_for specification) => _specification = specification;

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

   [PCT] public async Task tevents_published_while_the_subscriber_is_down_are_dropped_and_it_resumes_from_tevents_published_after_its_return()
   {
      await AwaitPublisherConnectionAsync();
      PublishTransactionally(sequenceNumber: 1);
      await _subscriberTeventHandlerGate.AwaitPassedThroughCountEqualToAsync(1);

      //The subscriber goes down in an orderly way: it leaves the registry while it is still running, and then its host is
      //disposed.
      _registry.Registry.RetractEndpointAddress(SubscriberEndpointDeclaration.Id, _subscriberEndpoint.Address!);
      await AwaitPublisherDisconnectionAsync();
      await _subscriberHost.DisposeAsync();

      //These tevents are dropped, because the publisher declared that it queues nothing for this peer.
      2.Through(4).ForEach(PublishTransactionally);

      _subscriberHost = CreateSubscriberHost();
      await _subscriberHost.StartAsync();
      await AwaitPublisherConnectionAsync();

      PublishTransactionally(sequenceNumber: 5);

      await _subscriberTeventHandlerGate.AwaitPassedThroughCountEqualToAsync(2);
      _handledSubscriberTevents.Select(it => it.SequenceNumber).SequenceEqual([1, 5]).Must().BeTrue();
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
