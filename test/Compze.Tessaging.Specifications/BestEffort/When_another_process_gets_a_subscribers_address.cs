using System.Threading.Channels;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Internals.Logging.Testing;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.BestEffort;

///<summary>The address that the publisher knows is a relay's. The relay first leads to the subscriber, and then to the<br/>
/// other process, as if the operating system had given it the subscriber's port. The publisher has not identified the<br/>
/// other process yet: the relay holds the query with which it asks the address again which endpoint listens there.</summary>
public abstract class When_another_process_gets_a_subscribers_address : UniversalTestBase
{
   static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(30);

   readonly List<int> _handledBySubscriber = [];
   readonly BaselineTopology _topology;
   DeliveryRelay _relay = null!;
   DeliveryRelay.Interruption _repeatedQuery = null!;
   ILogRecorder _log = null!;

   private protected When_another_process_gets_a_subscribers_address(bool enableOfflineQueueing) =>
      _topology = new BaselineTopology(enableOfflineQueueing, publisherDiscovery: new ControlledEndpointDiscovery(new FakeTimeProvider()));

   ControlledEndpointDiscovery Discovery => _topology.PublisherDiscovery;

   private protected abstract Task<EndpointAddress> StartOtherProcessAsync();

   private protected abstract ChannelReader<int> HandledByOtherProcess { get; }

   protected override async Task InitializeAsyncInternal()
   {
      await _topology.StartAsync();
      _relay = await DeliveryRelay.StartAsync(_topology.SubscriberEndpoint.Address!);
      await Discovery.ReconcileUntilCompletedAsync(_topology.ConnectPublisherAsync(_relay.Address));

      _log = ILogRecorder.Start(LogLevel.Warning);
      _repeatedQuery = _relay.SwitchToUnidentified(await StartOtherProcessAsync());
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _topology.DisposeAsync();
      if(_relay != null!) await _relay.DisposeAsync();
      if(_log != null!) _log.Dispose();
   }

   async Task AwaitNextHandledBySubscriberAsync() => _handledBySubscriber.Add(await _topology.AwaitNextTeventAsync());

   async Task DiscoverSubscriberAtOwnAddressAsync()
   {
      await Discovery.ReconcileUntilCompletedAsync(Discovery.DiscoverAsync(_topology.PublisherEndpoint)); //Lists the subscriber nowhere, and awaits the end of the publisher's connection to it.
      await Discovery.ReconcileUntilCompletedAsync(_topology.ConnectPublisherAsync(_topology.SubscriberEndpoint.Address!));
   }

   int FailedDeliveryCount => CountLoggedFailures("Best-effort delivery to endpoint");
   bool HasProbeFailed => CountLoggedFailures("Probing endpoint") > 0;

   int CountLoggedFailures(string messageStart) =>
      _log.Lines.Count(it => it.RenderedMessage.StartsWith(messageStart, StringComparison.Ordinal) && $"{it.Exception}".Contains($"{_relay.Address.Uri}", StringComparison.Ordinal));

   static async Task AwaitAsync(Func<bool> condition)
   {
      using var timeout = new CancellationTokenSource(WaitTimeout);
      while(!condition()) await Task.Delay(TimeSpan.FromMilliseconds(5), timeout.Token);
   }

   ///<summary>The publisher drops the first tevent, whose delivery fails, and then probes the address until the subscriber<br/>
   /// responds. The other two stay in the queue.</summary>
   async Task PublishThreeTeventsAndAwaitProbeAsync()
   {
      for(var number = 1; number <= 3; number++) await _topology.PublishAsync(number);
      await AwaitAsync(() => HasProbeFailed || HandledByOtherProcess.Count > 0);
   }

   async Task AssertOnlyFirstOfThreeQueuedTeventsIsLostAsync()
   {
      await DiscoverSubscriberAtOwnAddressAsync();
      await AwaitNextHandledBySubscriberAsync();
      await AwaitNextHandledBySubscriberAsync();
      _handledBySubscriber.Must().SequenceEqual([2, 3]);
      HandledByOtherProcess.Count.Must().Be(0);
   }

   public class that_is_another_endpoint : When_another_process_gets_a_subscribers_address
   {
      readonly OtherSubscriber _other = new();
      BestEffortEndpoint _otherEndpoint = null!;

      public that_is_another_endpoint() : this(enableOfflineQueueing: true) {}
      private protected that_is_another_endpoint(bool enableOfflineQueueing) : base(enableOfflineQueueing) {}

      private protected override ChannelReader<int> HandledByOtherProcess => _other.Handled;

      private protected override async Task<EndpointAddress> StartOtherProcessAsync()
      {
         _otherEndpoint = _other.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment());
         await _otherEndpoint.StartAsync();
         return _otherEndpoint.Address!;
      }

      protected override async Task DisposeAsyncInternal()
      {
         await base.DisposeAsyncInternal();
         if(_otherEndpoint != null!) await _otherEndpoint.DisposeAsync();
      }

      [PCT] public async Task it_receives_nothing_and_the_subscriber_gets_every_queued_tevent_but_the_one_whose_delivery_failed_once_discovered_at_another_address()
      {
         await PublishThreeTeventsAndAwaitProbeAsync();
         await AssertOnlyFirstOfThreeQueuedTeventsIsLostAsync();
      }

      [PCT] public async Task the_publisher_identifies_it_although_the_subscriber_is_still_listed_at_the_address_and_loses_no_more_tevents()
      {
         await PublishThreeTeventsAndAwaitProbeAsync();
         Discovery.Registry.AnnounceEndpointAddress(OtherSubscriber.Id, _relay.Address);
         _repeatedQuery.Forward();
         using var timeout = new CancellationTokenSource(WaitTimeout);
         await Discovery.ReconcileUntilCompletedAsync(_topology.PublisherEndpoint.AwaitReadinessAsync(ReadinessTypes.From(typeof(SecondEndpointOnlyTuery)), timeout.Token));
         await AssertOnlyFirstOfThreeQueuedTeventsIsLostAsync();
      }
   }

   public class that_is_another_endpoint_while_the_publisher_does_not_queue_tevents_for_the_subscriber() : that_is_another_endpoint(enableOfflineQueueing: false)
   {
      [PCT] public async Task it_receives_nothing_and_the_subscriber_gets_what_is_published_once_it_is_discovered_at_another_address()
      {
         for(var number = 1; number <= 2; number++)
         {
            await _topology.PublishAsync(number);
            var failureCount = number;
            await AwaitAsync(() => FailedDeliveryCount >= failureCount || HandledByOtherProcess.Count > 0);
         }
         HandledByOtherProcess.Count.Must().Be(0);

         await DiscoverSubscriberAtOwnAddressAsync();
         await _topology.PublishAsync(3);
         await AwaitNextHandledBySubscriberAsync();
         _handledBySubscriber.Must().SequenceEqual([3]);
      }
   }

   public class that_is_another_instance_of_the_subscriber() : When_another_process_gets_a_subscribers_address(enableOfflineQueueing: true)
   {
      readonly BaselineTopology _otherTopology = new();

      private protected override ChannelReader<int> HandledByOtherProcess => _otherTopology.Tevents;

      private protected override async Task<EndpointAddress> StartOtherProcessAsync()
      {
         await _otherTopology.SubscriberEndpoint.StartAsync();
         return _otherTopology.SubscriberEndpoint.Address!;
      }

      protected override async Task DisposeAsyncInternal()
      {
         await base.DisposeAsyncInternal();
         await _otherTopology.DisposeAsync();
      }

      [PCT] public async Task it_receives_nothing_while_the_publisher_has_not_identified_it_and_the_subscriber_gets_every_queued_tevent_but_the_one_whose_delivery_failed_once_discovered_at_another_address()
      {
         await PublishThreeTeventsAndAwaitProbeAsync();
         await AssertOnlyFirstOfThreeQueuedTeventsIsLostAsync();
      }
   }

   sealed class OtherSubscriber : BestEffortEndpointDeclaration<OtherSubscriber>, IEndpointIdentity
   {
      public static string Name => nameof(OtherSubscriber);
      public static EndpointId Id { get; } = new(Guid.Parse("3e8d1b57-c2f4-4a60-8b95-d04f7e6a1c38"));

      readonly Channel<int> _handled = Channel.CreateUnbounded<int>();
      internal ChannelReader<int> Handled => _handled.Reader;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingSpecificationTypeMappings();
      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle.ForTuery((SecondEndpointOnlyTuery _) => new TueryResult());
      protected override void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle) => handle.ForTevent((ICountTevent.Published it) => { _handled.Writer.TryWrite(it.Number); });
   }
}
