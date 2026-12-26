using System.Collections.Concurrent;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Observation;

public class Given_an_endpoint_observing_best_effort_tevents_from_other_endpoints_and_an_endpoint_publishing_them : UniversalTestBase
{
#pragma warning disable CA2213 // Disposed in DisposeAsyncInternal through the base lifecycle, which the analyzer cannot see
   readonly TestingEndpointHost _host;
#pragma warning restore CA2213
   readonly ExactlyOnceEndpoint _publishingEndpoint;
   readonly ExactlyOnceEndpoint _observingEndpoint;

   protected Given_an_endpoint_observing_best_effort_tevents_from_other_endpoints_and_an_endpoint_publishing_them()
   {
      _host = MatrixEndpointHost.Create();
      _publishingEndpoint = _host.RegisterEndpoint(new PublishingEndpointDeclaration());
      _observingEndpoint = _host.RegisterEndpoint(new ObservingEndpointDeclaration());
   }

   protected override async Task InitializeAsyncInternal()
   {
      await _host.StartAsync();
      await _host.AwaitEndpointsHaveDiscoveredEachOtherAsync();
   }

   protected override async Task DisposeAsyncInternal() => await _host.DisposeAsync();

   IDisposable ObserveAtSubscriber(ConcurrentQueue<int> observedSequenceNumbers, IThreadGate gate) =>
      _observingEndpoint.ServiceLocator.Resolve<IDynamicTeventObservers>().ObserveTevents(observe => observe.ForTevent((IPriceTevent.Quoted tevent) =>
      {
         observedSequenceNumbers.Enqueue(tevent.SequenceNumber);
         gate.AwaitPassThrough();
      }));

   void PublishAtSource(int sequenceNumber) =>
      _publishingEndpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWork(unitOfWork =>
         unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(new SampleBestEffortTevent { SequenceNumber = sequenceNumber }));

   public class with_a_dynamic_observer_created_right_before_tevent_1_is_published : Given_an_endpoint_observing_best_effort_tevents_from_other_endpoints_and_an_endpoint_publishing_them
   {
      ConcurrentQueue<int> ObservedSequenceNumbers { get; } = [];
      protected IThreadGate ObserverGate { get; } = IThreadGate.NewOpen(WaitTimeout.Seconds(10), nameof(ObserverGate));
      IDisposable Observation { get; set; } = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         //No wait between creating the observer and publishing: the observing endpoint's peer already routes the subscribed tevents to it.
         Observation = ObserveAtSubscriber(ObservedSequenceNumbers, ObserverGate);
         PublishAtSource(1);
         await ObserverGate.AwaitPassedThroughCountEqualToAsync(1);
      }

      [PCT] public void it_observes_tevent_1() => ObservedSequenceNumbers.Must().SequenceEqual([1]);

      public class after_it_is_disposed_and_a_second_dynamic_observer_observes_tevent_2 : with_a_dynamic_observer_created_right_before_tevent_1_is_published
      {
         readonly ConcurrentQueue<int> _secondObserverObservations = [];
         readonly IThreadGate _secondObserverGate = IThreadGate.NewOpen(WaitTimeout.Seconds(10), nameof(_secondObserverGate));

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            Observation.Dispose();
            ObserveAtSubscriber(_secondObserverObservations, _secondObserverGate);
            PublishAtSource(2);
            //Tevent 2 is enqueued for all the dynamic observers when it arrives. So once the second observer has observed it, it
            //is certain that it was not enqueued for the disposed one.
            await _secondObserverGate.AwaitPassedThroughCountEqualToAsync(1);
         }

         [PCT] public void the_disposed_observer_observed_only_tevent_1() => ObservedSequenceNumbers.Must().SequenceEqual([1]);

         [PCT] public void the_second_observer_observed_tevent_2() => _secondObserverObservations.Must().SequenceEqual([2]);
      }
   }

   class PublishingEndpointDeclaration : ExactlyOnceEndpointDeclaration<PublishingEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "PublishingBestEffort";
      public static EndpointId Id => new(Guid.Parse("2E8B5C71-94D3-4A6F-B0E2-7C13F58A9D46"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();
   }

   class ObservingEndpointDeclaration : ExactlyOnceEndpointDeclaration<ObservingEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "ObservingFromOtherEndpoints";
      public static EndpointId Id => new(Guid.Parse("D61F2A84-3B7E-4C95-8E0A-41B6C27F935D"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void Declare(ExactlyOnceEndpointBuilder endpoint) => endpoint.SubscribeForDynamicObservers<IPriceTevent.Quoted>();
   }
}
