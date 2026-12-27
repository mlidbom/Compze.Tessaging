using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Engine;
using Compze.Tessaging.Engine.Wiring;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.HandlerRegistration;

public class Given_a_container_without_an_endpoint_that_cannot_supply_what_a_handler_depends_on : UniversalTestBase
{
   const int TueryResult = 42;

   static IDependencyInjectionContainer BuildContainer(Action<ILocalTessagingEngineBuilder> declareEngine)
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.Register(Scoped.For<ResolvableComponent>().CreatedBy(() => new ResolvableComponent()),
                                 Scoped.For<UnresolvableComponent>().CreatedBy((IUnregisteredComponent _) => new UnresolvableComponent()))
             .LocalTessagingEngine(declareEngine);
      return builder.Build();
   }

   static string GetFailureMessage(Action useEngine)
   {
      var failure = Invoking(useEngine).Must().Throw<Exception>().Which;
      while(failure is not InvalidOperationException && failure.InnerException is {} cause) failure = cause;
      return failure.Must().BeAssignableTo<InvalidOperationException>().Actual.Message;
   }

   static void RegisterHandlersWithAvailableDependencies(ILocalTessagingEngineBuilder engine) => engine
      .RegisterTessageBusHandlers(handle => handle.BestEffortTevents.ForTevent((IHandledTevent _, ResolvableComponent _) => {}))
      .RegisterTypermediaHandlers(handle => handle.Tueries.ForTuery((HandledTuery _, ResolvableComponent _) => new NumberResource { Value = TueryResult }));

   public class because_a_tuery_handler_takes_a_component_that_depends_on_what_nobody_registered : Given_a_container_without_an_endpoint_that_cannot_supply_what_a_handler_depends_on
   {
      readonly IDependencyInjectionContainer _container = BuildContainer(engine =>
      {
         RegisterHandlersWithAvailableDependencies(engine);
         engine.RegisterTypermediaHandlers(handle => handle.Tueries.ForTuery((MissingDependencyTuery _, UnresolvableComponent _) => new NumberResource()));
      });

      protected override async Task DisposeAsyncInternal() => await _container.DisposeAsync();

      [PCT] public void publishing_a_tevent_that_another_handler_handles_fails_naming_the_handler_and_the_path_to_what_is_missing() =>
         AssertFailureNamesHandlerAndMissingDependency(() => _container.RootResolver.Resolve<IIndependentTeventPublisher>().Publish(new HandledTevent()));

      [PCT] public void publishing_again_fails_too()
      {
         var publisher = _container.RootResolver.Resolve<IIndependentTeventPublisher>();
         Invoking(() => publisher.Publish(new HandledTevent())).Must().Throw<Exception>();
         AssertFailureNamesHandlerAndMissingDependency(() => publisher.Publish(new HandledTevent()));
      }

      [PCT] public void executing_a_tuery_that_another_handler_handles_fails_naming_the_handler_and_the_path_to_what_is_missing() =>
         AssertFailureNamesHandlerAndMissingDependency(() => _container.RootResolver.Resolve<IIndependentLocalTypermediaNavigator>().Execute(new HandledTuery()));

      [PCT] public void resolving_the_engine_fails_naming_the_handler_and_the_path_to_what_is_missing() =>
         AssertFailureNamesHandlerAndMissingDependency(() => _container.RootResolver.Resolve<ILocalTessagingEngine>());

      static void AssertFailureNamesHandlerAndMissingDependency(Action useEngine)
      {
         var message = GetFailureMessage(useEngine);
         message.Must().Contain(typeof(MissingDependencyTuery).FullName!);
         message.Must().Contain($"{typeof(UnresolvableComponent).FullName} -> {typeof(IUnregisteredComponent).FullName}");
         message.Must().NotContain(typeof(HandledTuery).FullName!);
      }
   }

   public class because_an_observer_takes_what_nobody_registered : Given_a_container_without_an_endpoint_that_cannot_supply_what_a_handler_depends_on
   {
      readonly IDependencyInjectionContainer _container = BuildContainer(engine =>
      {
         RegisterHandlersWithAvailableDependencies(engine);
         engine.ObserveTevents(observe => observe.ForTevent((IObservedTevent _, IUnregisteredComponent _) => {}));
      });

      protected override async Task DisposeAsyncInternal() => await _container.DisposeAsync();

      [PCT] public void publishing_a_tevent_that_it_does_not_observe_fails_naming_what_it_observes_and_what_is_missing()
      {
         var message = GetFailureMessage(() => _container.RootResolver.Resolve<IIndependentTeventPublisher>().Publish(new HandledTevent()));
         message.Must().Contain(typeof(IObservedTevent).FullName!);
         message.Must().Contain(typeof(IUnregisteredComponent).FullName!);
      }
   }

   public class but_only_what_no_handler_depends_on_lacks_something : Given_a_container_without_an_endpoint_that_cannot_supply_what_a_handler_depends_on
   {
      //The container also registers UnresolvableComponent, but no handler depends on it.
      readonly IDependencyInjectionContainer _container = BuildContainer(RegisterHandlersWithAvailableDependencies);

      protected override async Task DisposeAsyncInternal() => await StopEngineAndDisposeAsync(_container);

      [PCT] public void its_handlers_run() =>
         _container.RootResolver.Resolve<IIndependentLocalTypermediaNavigator>().Execute(new HandledTuery()).Value.Must().Be(TueryResult);
   }

   public class but_it_allows_handlers_with_missing_dependencies : Given_a_container_without_an_endpoint_that_cannot_supply_what_a_handler_depends_on
   {
      readonly IDependencyInjectionContainer _container;
      readonly IIndependentLocalTypermediaNavigator _navigator;

      public but_it_allows_handlers_with_missing_dependencies()
      {
         _container = BuildContainer(engine =>
         {
            engine.AllowHandlersWithMissingDependencies();
            RegisterHandlersWithAvailableDependencies(engine);
            engine.RegisterTypermediaHandlers(handle => handle.Tueries.ForTuery((MissingDependencyTuery _, UnresolvableComponent _) => new NumberResource()));
         });
         _navigator = _container.RootResolver.Resolve<IIndependentLocalTypermediaNavigator>();
      }

      protected override async Task DisposeAsyncInternal() => await StopEngineAndDisposeAsync(_container);

      [PCT] public void a_handler_that_lacks_nothing_runs() => _navigator.Execute(new HandledTuery()).Value.Must().Be(TueryResult);

      [PCT] public void a_handler_that_lacks_something_fails_when_it_runs() => Invoking(() => _navigator.Execute(new MissingDependencyTuery())).Must().Throw<Exception>();
   }

   static async Task StopEngineAndDisposeAsync(IDependencyInjectionContainer container)
   {
      await container.RootResolver.Resolve<ILocalTessagingEngine>().StopAsync();
      await container.DisposeAsync();
   }

   interface IHandledTevent : ITevent;
   sealed class HandledTevent : IHandledTevent;

   interface IObservedTevent : ITevent;

   sealed class HandledTuery : StrictlyLocal.Tueries.StrictlyLocalTuery<HandledTuery, NumberResource>;
   sealed class MissingDependencyTuery : StrictlyLocal.Tueries.StrictlyLocalTuery<MissingDependencyTuery, NumberResource>;

   sealed class ResolvableComponent;

   interface IUnregisteredComponent;

   sealed class UnresolvableComponent;
}
