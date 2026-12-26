using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Hosting;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Threading.Tasks;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;

using static Compze.Must.MustActions;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Hosting;

public class Given_an_exactly_once_tessaging_endpoint_declaring_no_discovery_registry : UniversalTestBase
{
   static readonly WaitTimeout HandlerTimeout = WaitTimeout.Seconds(30);

   readonly IEndpointHost _host;
   readonly IDependencyInjectionContainer _root;
   readonly ExactlyOnceEndpoint _endpoint;
   readonly IThreadGate _localHandlerGate = IThreadGate.NewOpen(HandlerTimeout, "localTommandHandler");
   object? _resolvedHandlerDependency;

   public Given_an_exactly_once_tessaging_endpoint_declaring_no_discovery_registry()
   {
      //The test databases are registered in a root container that outlives the endpoint, as the documentation of their packages
      //requires. The endpoint's process lock is released after its container has been disposed, on a database session that the
      //pool opened.
      _root = TestEnv.DIContainer.CreateTestingContainerBuilder()._mutate(it => it.Registrar.RegisterMatrixDbPoolIfNeeded()).Build();
      _host = EndpointHost.Production.Create(() => _root.CreateCloneContainerBuilder(), new NoDiscoveryEnvironment());

      _endpoint = _host.RegisterEndpoint(new NoDiscoveryRegistryEndpointDeclaration(this));
   }

   class NoDiscoveryEnvironment : IEndpointEnvironment
   {
      public void Configure(EndpointBuilder endpointBuilder) =>
         endpointBuilder.ConfigureTransport(registrar => registrar.RegisterMatrixEndpointTransport());

      public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) =>
         endpointBuilder.ConfigurePersistence(registrar => registrar.RegisterMatrixEndpointPersistence(connectionStringName: endpointBuilder.Configuration.Id.ToString()));
   }

   class NoDiscoveryRegistryEndpointDeclaration : ExactlyOnceEndpointDeclaration<NoDiscoveryRegistryEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "NoDiscoveryRegistry";
      public static EndpointId Id { get; } = new(Guid.Parse("5B7E2F4A-9C81-4C56-8A3D-E1F60B924D7C"));

      readonly Given_an_exactly_once_tessaging_endpoint_declaring_no_discovery_registry _specification;
      internal NoDiscoveryRegistryEndpointDeclaration(Given_an_exactly_once_tessaging_endpoint_declaring_no_discovery_registry specification) => _specification = specification;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar
         .RequireIntegrationSpecificationTypeMappings()
         ._mutate(it => it.Register(Scoped.For<TommandHandlerDependency>().CreatedBy(() => new TommandHandlerDependency())));

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand((SelfSentTommand _) => _specification._localHandlerGate.AwaitPassThroughAsync())
         .ForTommand((DependencyResolvingTommand _, TommandHandlerDependency resolved) =>
          {
             _specification._resolvedHandlerDependency = resolved;
             return Task.CompletedTask;
          })
         .ForTommand((FailingHandlerTommand _, IUnitOfWorkResolver _) => Task.FromException(new LocalTommandHandlerFailure()));
   }

   protected override async Task InitializeAsyncInternal() => await _host.StartAsync().caf();

   protected override async Task DisposeAsyncInternal()
   {
      await _host.DisposeAsync().caf();
      await _root.DisposeAsync().caf();
   }

   [PCT] public void the_endpoint_starts_and_runs() => _endpoint.IsRunning.Must().BeTrue();

   [PCT] public async Task a_tommand_served_by_the_local_handler_map_executes_inline_in_the_senders_unit_of_work_before_send_returns()
   {
      await _endpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new SelfSentTommand());

      //No waiting: inline execution is synchronous with the send, so the handler has already run.
      _localHandlerGate.Passed.Must().Be(1);
   }

   [PCT] public async Task a_failing_local_tommand_handler_fails_the_senders_execution() =>
      await InvokingAsync(async () => await _endpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new FailingHandlerTommand()))
         .Must().ThrowAsync<LocalTommandHandlerFailure>();

   [PCT] public async Task a_tommand_handler_declared_through_the_with_dependency_overload_receives_its_dependency_resolved()
   {
      await _endpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new DependencyResolvingTommand());

      //No waiting: inline execution is synchronous with the send, so the handler has already run.
      _resolvedHandlerDependency.Must().NotBeNull();
   }

   protected internal class SelfSentTommand : Remotable.ExactlyOnce.Tommand;
   protected internal class DependencyResolvingTommand : Remotable.ExactlyOnce.Tommand;
   protected internal class FailingHandlerTommand : Remotable.ExactlyOnce.Tommand;
   class LocalTommandHandlerFailure : Exception;
   class TommandHandlerDependency;
}
