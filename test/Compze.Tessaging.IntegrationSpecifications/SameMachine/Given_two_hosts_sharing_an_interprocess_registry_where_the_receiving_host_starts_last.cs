using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Hosting;
using Compze.Hosting.SameMachine;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Internals.Testing;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageTypes;
using Compze.Tests.Infrastructure;
using Compze.Tessaging.Tests.Infrastructure.Hosting;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.SameMachine;

public class Given_two_hosts_sharing_an_interprocess_registry_where_the_receiving_host_starts_last : UniversalTestBase
{
   readonly TemporaryEndpointRegistry _registry = new();
   readonly IDependencyInjectionContainer _root;
   readonly IEndpointHost _senderHost;
   readonly IEndpointHost _receiverHost;
   readonly ExactlyOnceEndpoint _senderEndpoint;
   readonly IThreadGate _receivedTommandGate = IThreadGate.NewOpen(WaitTimeout.Seconds(1), "receivedTommand");

   public Given_two_hosts_sharing_an_interprocess_registry_where_the_receiving_host_starts_last()
   {
      //The endpoints run in production hosts and find each other through the shared interprocess registry, as separate processes
      //would, and not through a testing host's own registry. The test databases are registered in a root container that outlives
      //the endpoints, as the documentation of their packages requires. An endpoint's process lock is released after its container
      //has been disposed, on a database session that the pool opened.
      _root = TestEnv.DIContainer.CreateTestingContainerBuilder()._mutate(it => it.Registrar.RegisterMatrixDbPoolIfNeeded()).Build();
      _senderHost = EndpointHost.Production.Create(CreateEndpointContainerBuilder, new SharedRegistryEnvironment(_registry.Registry));
      _senderEndpoint = _senderHost.RegisterEndpoint(new SenderEndpointDeclaration());

      _receiverHost = EndpointHost.Production.Create(CreateEndpointContainerBuilder, new SharedRegistryEnvironment(_registry.Registry));
      _receiverHost.RegisterEndpoint(new ReceiverEndpointDeclaration(this));
   }

   IContainerBuilder CreateEndpointContainerBuilder() => _root.CreateCloneContainerBuilder();

   class SharedRegistryEnvironment : IEndpointEnvironment
   {
      readonly InterprocessEndpointRegistry _registry;
      internal SharedRegistryEnvironment(InterprocessEndpointRegistry registry) => _registry = registry;

      public void Configure(EndpointBuilder endpointBuilder)
      {
         endpointBuilder.ConfigureTransport(registrar => registrar.RegisterMatrixEndpointTransport());
         endpointBuilder.ParticipateIn(_registry);
      }

      public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) =>
         endpointBuilder.ConfigurePersistence(registrar => registrar.RegisterMatrixEndpointPersistence(connectionStringName: endpointBuilder.Configuration.Id.ToString()));
   }

   class SenderEndpointDeclaration : ExactlyOnceEndpointDeclaration<SenderEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "Sender";
      public static EndpointId Id { get; } = new(Guid.Parse("DE099D03-3D85-4225-8BEA-D567846AB792"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();
   }

   class ReceiverEndpointDeclaration : ExactlyOnceEndpointDeclaration<ReceiverEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "Receiver";
      public static EndpointId Id { get; } = new(Guid.Parse("90127B1C-2630-4C2E-969E-1E22D9D594A7"));

      readonly Given_two_hosts_sharing_an_interprocess_registry_where_the_receiving_host_starts_last _specification;
      internal ReceiverEndpointDeclaration(Given_two_hosts_sharing_an_interprocess_registry_where_the_receiving_host_starts_last specification) => _specification = specification;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand((ReconciliationTommand _) => _specification._receivedTommandGate.AwaitPassThroughAsync());
   }

   protected override async Task InitializeAsyncInternal()
   {
      await _senderHost.StartAsync();
      await _receiverHost.StartAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _senderHost.DisposeAsync();
      await _receiverHost.DisposeAsync();
      await _root.DisposeAsync();
      _registry.Dispose();
   }

   [PCT] public async Task a_tommand_sent_by_the_sender_reaches_the_receivers_handler_once_reconciliation_has_discovered_it()
   {
      //The send waits until the sender's reconciliation loop has discovered the receiver. It throws if that takes longer than the
      //sender's handler-availability timeout, which is 30 seconds by default. This loop retries a send that throws earlier.
      var retryDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
      while(true)
      {
         try
         {
            await _senderEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new ReconciliationTommand());
            break;
         }
#pragma warning disable CA1031 //Retries until the deadline. After that the filter is false, and the exception propagates.
         catch(Exception) when(DateTime.UtcNow < retryDeadline)
#pragma warning restore CA1031
         {
            await Task.Delay(100);
         }
      }

      await _receivedTommandGate.AwaitPassedThroughCountEqualToAsync(1, timeout: WaitTimeout.Seconds(15));
   }

   internal class ReconciliationTommand : Remotable.ExactlyOnce.Tommand;
}
