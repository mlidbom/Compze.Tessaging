using Compze.Tessaging.Endpoints;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Hosting;
using Compze.Hosting.SameMachine;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Internals.Testing;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tests.SameMachine.EndpointHostProcess;
//The unqualified name Program silently resolves to the entry point xUnit v3 generates into THIS test assembly, not to the endpoint host process's class.
using EndpointHostProcessProgram = Compze.Tests.SameMachine.EndpointHostProcess.Program;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

using Compze.TypeIdentifiers.DependencyInjection;
using Compze.Tests.Infrastructure.FileSystem;
using Compze.UnitOfWork;

namespace Compze.Tessaging.IntegrationSpecifications.SameMachine;

public class Given_a_separate_process_hosting_a_distributed_tessaging_endpoint_discovered_through_a_shared_interprocess_registry : UniversalTestBase
{
   readonly TemporaryDirectory _workDirectory = new();
   readonly InterprocessEndpointRegistry _registry;
   readonly EndpointHostProcessHandle _endpointHostProcess;
   readonly IEndpointHost _specificationHost;
   readonly BestEffortEndpoint _specificationEndpoint;
   readonly ManualResetEventSlim _replyTeventReceived = new();

   public Given_a_separate_process_hosting_a_distributed_tessaging_endpoint_discovered_through_a_shared_interprocess_registry()
   {

      var registryName = _workDirectory.Directory.Name;
      _registry = InterprocessEndpointRegistry.OpenOrCreate(registryName, _workDirectory.Directory);

      _endpointHostProcess = EndpointHostProcessHandle.Start(registryName, _workDirectory.Directory, EndpointHostProcessProgram.DatabaselessComposition);

      _specificationHost = EndpointHost.Production.Create(() => TestEnv.DIContainer.CreateTestingContainerBuilder(),
                                                          new SharedRegistryEnvironment(_registry));
      _specificationEndpoint = _specificationHost.RegisterEndpoint(new SpecificationEndpointDeclaration(this));
   }

   class SharedRegistryEnvironment : IEndpointEnvironment
   {
      readonly InterprocessEndpointRegistry _registry;
      internal SharedRegistryEnvironment(InterprocessEndpointRegistry registry) => _registry = registry;

      public void Configure(EndpointBuilder endpointBuilder)
      {
         endpointBuilder.ConfigureTransport(registrar => registrar.RegisterMatrixEndpointTransport());
         endpointBuilder.ParticipateIn(_registry);
      }

      public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) {}
   }

   class SpecificationEndpointDeclaration : BestEffortEndpointDeclaration<SpecificationProcessEndpointIdentity>
   {
      readonly Given_a_separate_process_hosting_a_distributed_tessaging_endpoint_discovered_through_a_shared_interprocess_registry _specification;
      internal SpecificationEndpointDeclaration(Given_a_separate_process_hosting_a_distributed_tessaging_endpoint_discovered_through_a_shared_interprocess_registry specification) => _specification = specification;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMappedTypesFromAssemblyContaining<HostProcessTommand>();

      protected override IReadOnlyList<EndpointId> RequiredPeers => [EndpointHostProcessEndpointIdentity.Id];

      protected override void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle) => handle
         .ForTevent((IEndpointHostProcessTevent.Replied _) => _specification._replyTeventReceived.Set());
   }

   protected override async Task InitializeAsyncInternal()
   {
      await _specificationHost.StartAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _specificationHost.DisposeAsync();
      await _endpointHostProcess.DisposeAsync();
      _registry.Dispose();
      _workDirectory.Dispose();
   }

   [PCT] public void a_best_effort_tevent_published_here_before_discovery_is_handled_there_and_its_reply_tevent_comes_back()
   {
      //The tevent is published only once, before either process has discovered the other. Each process requires the other's
      //endpoint. So the tevent is held until the endpoint host process has been discovered, and its reply is held for this
      //endpoint in the same way. The order in which the processes start therefore doesn't matter (see
      //src/Compze.Tessaging/dev_docs/peers.md).
      _specificationEndpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWork(unitOfWork =>
         unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(new SpecificationProcessTevent()));

      if(!_replyTeventReceived.Wait(TimeSpan.FromSeconds(30)))
      {
         _endpointHostProcess.ThrowIfProcessExited();
         throw new InvalidOperationException($"No best-effort tevent round trip completed within the deadline.{Environment.NewLine}{_endpointHostProcess.ConsoleOutput}");
      }
   }
}
