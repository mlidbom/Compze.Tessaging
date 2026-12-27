using System.Collections.Concurrent;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure.Threading;
using Compze.Tests.Infrastructure.Matrix;
using Compze.UnitOfWork;

namespace Compze.Tessaging.Specifications.BestEffort.Handover;

sealed class HandoverTopology : IAsyncDisposable
{
   internal const string StartNotice = "start notice";
   internal static string FormatHandlingStarted(int number) => $"{number} began";
   internal static string FormatHandled(int number) => $"{number} handled";
   internal static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(30);

   readonly ConcurrentDictionary<int, TaskCompletionSource> _pausedHandlings = [];
   readonly List<PublisherInstance> _publisherInstances = [];
   internal OccurrenceRecorder OccurrenceRecorder { get; } = new(WaitTimeout);
   internal BestEffortEndpoint Subscriber { get; }

   HandoverTopology(TimeProvider? subscriberClock)
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      if(subscriberClock != null) builder.Registrar.Register(Singleton.For<TimeProvider>().Instance(subscriberClock));
      Subscriber = new SubscriberDeclaration(this).Build(builder, new DiscoveryEnvironment());
   }

   internal static async Task<HandoverTopology> StartAsync(TimeProvider? subscriberClock = null)
   {
      var topology = new HandoverTopology(subscriberClock);
      await topology.Subscriber.StartAsync();
      return topology;
   }

   internal async Task<PublisherInstance> StartPublisherInstanceAsync()
   {
      await WaitForNextInstanceTimestampAsync();
      var instance = new PublisherInstance(this);
      _publisherInstances.Add(instance);
      await instance.Endpoint.StartAsync();
      _lastInstanceStartupCompletedAt = DateTimeOffset.UtcNow;
      return instance;
   }

   DateTimeOffset _lastInstanceStartupCompletedAt = DateTimeOffset.MinValue;

   async Task WaitForNextInstanceTimestampAsync()
   {
      while(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() <= _lastInstanceStartupCompletedAt.ToUnixTimeMilliseconds())
         await Task.Delay(TimeSpan.FromMilliseconds(1));
   }

   internal void PauseTeventHandling(int number) => _pausedHandlings[number] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
   internal void ResumeTeventHandling(int number) => _pausedHandlings[number].SetResult();

   public async ValueTask DisposeAsync()
   {
      foreach(var held in _pausedHandlings.Values) held.TrySetResult();
      await Subscriber.DisposeAsync();
      foreach(var instance in _publisherInstances) await instance.DisposeAsync();
   }

   internal sealed class PublisherInstance : IAsyncDisposable
   {
      readonly HandoverTopology _topology;
      readonly ControlledEndpointDiscovery _discovery = new();
      bool _disposed;
      internal BestEffortEndpoint Endpoint { get; }

      internal PublisherInstance(HandoverTopology topology)
      {
         _topology = topology;
         Endpoint = new PublisherDeclaration().Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment(_discovery));
      }

      internal Task DiscoverSubscriberAsync(EndpointAddress? relayAddress = null) =>
         _discovery.DiscoverAsync(Endpoint, new ControlledEndpointDiscovery.Peer(_topology.Subscriber, typeof(AddTuery), relayAddress));

      internal Task PublishAsync(int number) => Endpoint.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(new CountedPublication { Number = number });

      public async ValueTask DisposeAsync()
      {
         if(_disposed) return;
         _disposed = true;
         await Endpoint.DisposeAsync();
         _discovery.Dispose();
      }
   }

   sealed class PublisherDeclaration : BestEffortEndpointDeclaration<PublisherDeclaration>, IEndpointIdentity
   {
      public static string Name => "HandingOverPublisher";
      public static EndpointId Id { get; } = new(Guid.Parse("4f0e8a51-9d3c-4b7e-a2f6-1c85d9e07b34"));
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingSpecificationTypeMappings();
   }

   sealed class SubscriberDeclaration(HandoverTopology topology) : BestEffortEndpointDeclaration<SubscriberDeclaration>, IEndpointIdentity
   {
      readonly HandoverTopology _topology = topology;
      public static string Name => "SubscriberOfTheHandingOverPublisher";
      public static EndpointId Id { get; } = new(Guid.Parse("a7d2c6e9-3b18-4f05-8e4a-0c9b17f52d68"));
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingSpecificationTypeMappings();
      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle.ForTuery((AddTuery it) => new NumberResource { Value = it.Left + it.Right });

      protected override void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle) =>
         handle.ForTevent(async (ICountTevent.Published it, IUnitOfWorkResolver _) =>
         {
            _topology.OccurrenceRecorder.Record(FormatHandlingStarted(it.Number));
            if(_topology._pausedHandlings.TryGetValue(it.Number, out var held)) await held.Task.WaitAsync(WaitTimeout);
            _topology.OccurrenceRecorder.Record(FormatHandled(it.Number));
         });

      protected override void Declare(BestEffortEndpointBuilder endpoint) =>
         endpoint.BestEffortSubscriptionNotifications.OnDeliveryStartedOrResumedFrom(PublisherDeclaration.Id, (_, _) =>
         {
            _topology.OccurrenceRecorder.Record(StartNotice);
            return Task.CompletedTask;
         });
   }
}
