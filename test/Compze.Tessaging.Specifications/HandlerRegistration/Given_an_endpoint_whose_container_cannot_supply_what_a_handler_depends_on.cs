using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.Specifications.AtLeastOnce;
using Compze.Tessaging.Specifications.TessageBus;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageBus.AtLeastOnce;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.UnitOfWork;
using static Compze.Must.MustActions;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.HandlerRegistration;

public class Given_an_endpoint_whose_container_cannot_supply_what_a_handler_depends_on : UniversalTestBase
{
   readonly TestingEndpointHost _host = MatrixEndpointHost.Create();

   protected override async Task DisposeAsyncInternal() => await _host.DisposeAsync();

   string GetBuildFailureMessage(Action<ExactlyOnceEndpointBuilder> declare) =>
      Invoking(() => _host.RegisterEndpoint(new TestEndpoint(declare))).Must().Throw<InvalidOperationException>().Which.Message;

   [PCT] public void building_it_fails_naming_the_handler_and_the_component_it_takes_that_nobody_registered()
   {
      var message = GetBuildFailureMessage(endpoint => endpoint.RegisterTypermediaHandlers(
         handle => handle.Tueries.ForTuery((NumberTuery _, IUnregisteredComponent _) => new NumberResource())));
      message.Must().Contain(typeof(NumberTuery).FullName!);
      message.Must().Contain(typeof(IUnregisteredComponent).FullName!);
   }

   [PCT] public void building_it_fails_naming_the_path_to_what_a_component_the_handler_takes_depends_on_through_another()
   {
      var message = GetBuildFailureMessage(endpoint => endpoint.RegisterTypermediaHandlers(
         handle => handle.Tueries.ForTuery((NumberTuery _, IndirectlyUnresolvableComponent _) => new NumberResource())));
      message.Must().Contain($"{typeof(IndirectlyUnresolvableComponent).FullName} -> {typeof(UnresolvableComponent).FullName} -> {typeof(IUnregisteredComponent).FullName}");
   }

   [PCT] public void building_it_fails_naming_each_handler_that_lacks_something_and_none_that_does_not()
   {
      var message = GetBuildFailureMessage(endpoint => endpoint.RegisterTypermediaHandlers(handle =>
      {
         handle.Tueries.ForTuery((NumberTuery _, IUnregisteredComponent _) => new NumberResource())
               .ForTuery((AddTuery _, ResolvableComponent _) => new NumberResource());
         handle.Tommands.ForTommand((LoopbackTommand _, ResolvableComponent _, UnresolvableComponent _) => new NumberResource());
      }));
      message.Must().Contain(typeof(NumberTuery).FullName!);
      message.Must().Contain(typeof(LoopbackTommand).FullName!);
      message.Must().NotContain(typeof(AddTuery).FullName!);
   }

   public class building_it_fails_naming_the_tessage_type_of_a_handler_of : Given_an_endpoint_whose_container_cannot_supply_what_a_handler_depends_on
   {
      [PCT] public void a_typermedia_tommand_that_returns_nothing() => GetFailureMessageForTypermediaHandler(
         handle => handle.Tommands.ForTommand((RecordNumberVoidTommand _, IUnregisteredComponent _) => {})).Must().Contain(typeof(RecordNumberVoidTommand).FullName!);

      [PCT] public void a_typermedia_tommand_that_returns_a_result() => GetFailureMessageForTypermediaHandler(
         handle => handle.Tommands.ForTommand((LoopbackTommand _, IUnregisteredComponent _) => Task.FromResult(new NumberResource()))).Must().Contain(typeof(LoopbackTommand).FullName!);

      [PCT] public void a_non_transactional_typermedia_tommand_that_returns_nothing() => GetFailureMessageForTypermediaHandler(
         handle => handle.NonTransactionalTommands.ForTommand((ExternalActionVoidTommand _, IUnregisteredComponent _, CancellationToken _) => {})).Must().Contain(typeof(ExternalActionVoidTommand).FullName!);

      [PCT] public void a_non_transactional_typermedia_tommand_that_returns_a_result() => GetFailureMessageForTypermediaHandler(
         handle => handle.NonTransactionalTommands.ForTommand((ExternalActionTommand _, IUnregisteredComponent _, CancellationToken _) => Task.FromResult(new ExternalActionResult()))).Must().Contain(typeof(ExternalActionTommand).FullName!);

      [PCT] public void best_effort_tevents() => GetBuildFailureMessage(endpoint => endpoint.RegisterTessageBusHandlers(
         handle => handle.BestEffortTevents.ForTevent((ICancellationTevent.WithCancellationWaitingHandler _, IUnregisteredComponent _) => {}))).Must().Contain(typeof(ICancellationTevent.WithCancellationWaitingHandler).FullName!);

      [PCT] public void exactly_once_tevents() => GetBuildFailureMessage(endpoint => endpoint.RegisterTessageBusHandlers(
         handle => handle.ExactlyOnceTevents.ForTevent((IHandlingOrderTevent.WithOrderedHandler _, IUnregisteredComponent _) => {}))).Must().Contain(typeof(IHandlingOrderTevent.WithOrderedHandler).FullName!);

      [PCT] public void an_exactly_once_tommand() => GetBuildFailureMessage(endpoint => endpoint.RegisterTessageBusHandlers(
         handle => handle.ExactlyOnceTommands.ForTommand((UnhandledTommand _, IUnregisteredComponent _) => {}))).Must().Contain(typeof(UnhandledTommand).FullName!);

      [PCT] public void a_deferred_tommand() => GetBuildFailureMessage(endpoint => endpoint.RegisterDeferredTessageBusHandlers(
         handle => handle.ForTommand((OrderedStep _, IUnregisteredComponent _) => Task.CompletedTask))).Must().Contain(typeof(OrderedStep).FullName!);

      [PCT] public void an_at_least_once_tommand() => GetBuildFailureMessage(endpoint => endpoint.RegisterNonTransactionalAtLeastOnceTommandHandlers(
         handle => handle.ForTommand((OutsideStep _, IUnregisteredComponent _) => new TommandHandlerResult(), new TommandExecutionPolicy<OutsideStep> { MaximumConcurrentHandlingAttempts = 1, HandlingAttemptTimeout = TimeSpan.FromMinutes(1), RetryPolicy = RetryPolicy.RetryForever }))).Must().Contain(typeof(OutsideStep).FullName!);

      [PCT] public void observed_tevents() => GetBuildFailureMessage(endpoint => endpoint.ObserveTevents(
         observe => observe.ForTevent((ICancellationTevent _, IUnregisteredComponent _) => {}))).Must().Contain(typeof(ICancellationTevent).FullName!);

      [PCT] public void observed_tevents_per_unit_of_work() => GetBuildFailureMessage(endpoint => endpoint.ObserveTevents(
         observe => observe.ForTeventsPerUnitOfWork((IReadOnlyList<ICancellationTevent> _, IUnregisteredComponent _) => {}))).Must().Contain(typeof(ICancellationTevent).FullName!);

      string GetFailureMessageForTypermediaHandler(Action<ITypermediaHandlerRegistrar> register) => GetBuildFailureMessage(endpoint => endpoint.RegisterTypermediaHandlers(register));
   }

   public class because_a_handler_that_runs_outside_any_unit_of_work_takes_one : Given_an_endpoint_whose_container_cannot_supply_what_a_handler_depends_on
   {
      [PCT] public void building_it_fails_naming_the_handler_and_saying_that_it_runs_outside_any_unit_of_work()
      {
         var message = GetBuildFailureMessage(endpoint => endpoint.RegisterTypermediaHandlers(
            handle => handle.Tueries.ForTuery((NumberTuery _, ResolvableComponent _, IUnitOfWorkResolver _) => new NumberResource())));
         message.Must().Contain(typeof(NumberTuery).FullName!);
         message.Must().Contain("runs outside any unit of work");
      }
   }

   public class but_only_what_no_handler_depends_on_lacks_something : Given_an_endpoint_whose_container_cannot_supply_what_a_handler_depends_on
   {
      [PCT] public async Task the_endpoint_starts_and_its_handlers_run()
      {
         //The endpoint also registers UnresolvableComponent and IndirectlyUnresolvableComponent, but none of its handlers'
         //dependencies depends on them.
         var endpoint = _host.RegisterEndpoint(new TestEndpoint(it => it.RegisterTypermediaHandlers(
            handle => handle.Tueries.ForTuery((NumberTuery _, ResolvableComponent _) => new NumberResource { Value = 1 }))));
         await _host.StartAsync();

         (await endpoint.ServiceLocator.Resolve<IRemotableTypermediaNavigator>().GetAsync(new NumberTuery())).Value.Must().Be(1);
      }

      [PCT] public async Task a_handler_can_take_what_the_container_supplies_with_no_registration()
      {
         var endpoint = _host.RegisterEndpoint(new TestEndpoint(it => it.RegisterTypermediaHandlers(
            handle => handle.Tueries.ForTuery((NumberTuery _, ResolvableComponent _, IScopeResolver _, IScopeFactory _, TimeProvider _) => new NumberResource { Value = 1 }))));
         await _host.StartAsync();

         (await endpoint.ServiceLocator.Resolve<IRemotableTypermediaNavigator>().GetAsync(new NumberTuery())).Value.Must().Be(1);
      }
   }

   public class but_it_allows_handlers_with_missing_dependencies : Given_an_endpoint_whose_container_cannot_supply_what_a_handler_depends_on
   {
      IRemotableTypermediaNavigator _navigator = null!;

      protected override async Task InitializeAsyncInternal()
      {
         var endpoint = _host.RegisterEndpoint(new TestEndpoint(it =>
         {
            it.AllowHandlersWithMissingDependencies();
            it.RegisterTypermediaHandlers(handle => handle.Tueries.ForTuery((NumberTuery _, ResolvableComponent _) => new NumberResource { Value = 1 })
                                                                  .ForTuery((AddTuery _, UnresolvableComponent _) => new NumberResource()));
         }));
         await _host.StartAsync();
         _navigator = endpoint.ServiceLocator.Resolve<IRemotableTypermediaNavigator>();
      }

      [PCT] public async Task it_starts_and_a_handler_that_lacks_nothing_runs() => (await _navigator.GetAsync(new NumberTuery())).Value.Must().Be(1);

      [PCT] public async Task a_handler_that_lacks_something_fails_when_it_runs() =>
         await InvokingAsync(() => _navigator.GetAsync(new AddTuery())).Must().ThrowAsync<TessageHandlerFailedException>();
   }

   sealed class TestEndpoint(Action<ExactlyOnceEndpointBuilder> declare) : ExactlyOnceEndpointDeclaration<TestEndpoint>, IEndpointIdentity
   {
      readonly Action<ExactlyOnceEndpointBuilder> _declare = declare;

      public static string Name => "HandlerLackingADependency";
      public static EndpointId Id { get; } = new(Guid.Parse("e81d5b0c-3f6a-4c72-8b19-a4d20c7e9f53"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar
        .RequireTessagingSpecificationTypeMappings()
        .Register(Scoped.For<ResolvableComponent>().CreatedBy(() => new ResolvableComponent()),
                  Scoped.For<UnresolvableComponent>().CreatedBy((IUnregisteredComponent _) => new UnresolvableComponent()),
                  Scoped.For<IndirectlyUnresolvableComponent>().CreatedBy((UnresolvableComponent _) => new IndirectlyUnresolvableComponent()));

      protected override void Declare(ExactlyOnceEndpointBuilder endpoint) => _declare(endpoint);
   }

   sealed class ResolvableComponent;

   interface IUnregisteredComponent;

   sealed class UnresolvableComponent;
   sealed class IndirectlyUnresolvableComponent;
}
