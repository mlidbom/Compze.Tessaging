using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tessaging.IntegrationSpecifications.Hosting;
using Compze.Tessaging.IntegrationSpecifications.InProcess;
using static Compze.Must.MustActions;
using Compze.Tessaging.Tests.Infrastructure.Hosting;
using Compze.Tests.Infrastructure.SystemBX;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.EndpointLifecycle;

public class Given_an_endpoint_whose_stop_fails_retracting_its_address : UniversalTestBase
{
   private protected InvalidOperationException? ComponentDisposalFailure;
   private protected InvalidOperationException? ObserverFailure;
   private protected BestEffortEndpoint? FailingEndpoint;
   private protected Exception RetractionFailure = null!;
   private protected Exception? DisposalFailure;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      using var registry = new TemporaryEndpointRegistry();
      FailingEndpoint = new FailingEndpointDeclaration(ComponentDisposalFailure, ObserverFailure).Build(TestEnv.DIContainer.CreateTestingContainerBuilder(),
                                                                                                       MatrixBestEffortEnvironment.WithAnnouncement(registry.Registry));
      await FailingEndpoint.StartAsync();
      if(ComponentDisposalFailure != null) FailingEndpoint.ServiceLocator.Resolve<DisposalFailingComponent>();
      if(ObserverFailure != null) await FailingEndpoint.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(new SpecialGreetingRequestedTevent());
   }

   private protected async Task<Exception> GetStopFailureAsync() =>
      (await InvokingAsync(() => FailingEndpoint!.Stopped).Must().ThrowAsync<ObjectDisposedException>()).Which;

   protected override async Task DisposeAsyncInternal()
   {
      if(FailingEndpoint != null) await FailingEndpoint.DisposeAsync(); //Has an effect only if the specification failed before it disposed the endpoint. A second disposal does nothing.
      await base.DisposeAsyncInternal();
   }

   public class when_it_is_disposed : Given_an_endpoint_whose_stop_fails_retracting_its_address
   {
      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         DisposalFailure = await FailingEndpoint!.DisposeAndCaptureFailureAsync();
         RetractionFailure = await GetStopFailureAsync();
      }

      [PCT] public void the_disposal_throws_the_retraction_failure_the_stop_ended_on() => DisposalFailure.Must().Be(RetractionFailure);

      public class and_disposing_a_component_of_its_container_fails : when_it_is_disposed
      {
         public and_disposing_a_component_of_its_container_fails() => ComponentDisposalFailure = new("The component failed to dispose.");

         [PCT] public void the_disposal_throws_the_retraction_failure_then_the_component_disposal_failure() =>
            DisposalFailure.Must().Satisfy(it => it is AggregateException aggregate && aggregate.InnerExceptions.SequenceEqual([RetractionFailure, ComponentDisposalFailure!]));
      }

      public class and_one_of_its_tevent_observers_failed : when_it_is_disposed
      {
         public and_one_of_its_tevent_observers_failed() => ObserverFailure = new("The observer failed.");

         [PCT] public void the_disposal_throws_the_retraction_failure_then_the_observer_failure() =>
            DisposalFailure.Must().Satisfy(it => it is AggregateException aggregate && aggregate.Flatten().InnerExceptions.SequenceEqual([RetractionFailure, ObserverFailure!]));
      }
   }

   public class when_it_is_stopped_then_disposed : Given_an_endpoint_whose_stop_fails_retracting_its_address
   {
      Exception _stopFailure = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _stopFailure = (await InvokingAsync(() => FailingEndpoint!.StopAsync()).Must().ThrowAsync<Exception>()).Which;
         DisposalFailure = await FailingEndpoint!.DisposeAndCaptureFailureAsync();
         RetractionFailure = await GetStopFailureAsync();
      }

      [PCT] public void the_stop_throws_the_retraction_failure() => _stopFailure.Must().Be(RetractionFailure);

      [PCT] public void the_disposal_throws_nothing() => (DisposalFailure?.ToString()).Must().BeNull();

      public class and_disposing_a_component_of_its_container_fails : when_it_is_stopped_then_disposed
      {
         public and_disposing_a_component_of_its_container_fails() => ComponentDisposalFailure = new("The component failed to dispose.");

         [PCT] public void the_disposal_throws_only_the_component_disposal_failure() => DisposalFailure.Must().Be(ComponentDisposalFailure);
      }

      public class and_one_of_its_tevent_observers_failed : when_it_is_stopped_then_disposed
      {
         public and_one_of_its_tevent_observers_failed() => ObserverFailure = new("The observer failed.");

         [PCT] public void the_disposal_throws_only_the_observer_failure() =>
            DisposalFailure.Must().Satisfy(it => it is AggregateException aggregate && aggregate.Flatten().InnerExceptions.SequenceEqual([ObserverFailure!]));
      }
   }

   sealed class FailingEndpointDeclaration(Exception? componentDisposalFailure, Exception? observerFailure) : BestEffortEndpointDeclaration<FailingEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => nameof(FailingEndpointDeclaration);
      public static EndpointId Id { get; } = new(Guid.Parse("4c4f02e6-6f43-4d3b-9a1e-2a8a51f7b6d3"));

      readonly Exception? _componentDisposalFailure = componentDisposalFailure;
      readonly Exception? _observerFailure = observerFailure;

      protected override void RegisterComponents(IComponentRegistrar registrar)
      {
         registrar.RequireIntegrationSpecificationTypeMappings();
         if(_componentDisposalFailure is {} failure)
            registrar.Register(Singleton.For<DisposalFailingComponent>().CreatedBy(() => new DisposalFailingComponent(failure)));
      }

      protected override void ObserveTevents(ITeventObservationRegistrar observe)
      {
         if(_observerFailure != null) observe.ForTevent<IGreetingTevent.Requested>(ThrowObservationFailure);
      }

      void ThrowObservationFailure(IGreetingTevent.Requested tevent, IScopeResolver scope) => throw _observerFailure!;
   }

   sealed class DisposalFailingComponent : IDisposable
   {
      readonly Exception _failure;
      internal DisposalFailingComponent(Exception failure) => _failure = failure;
      public void Dispose() => throw _failure;
   }
}
