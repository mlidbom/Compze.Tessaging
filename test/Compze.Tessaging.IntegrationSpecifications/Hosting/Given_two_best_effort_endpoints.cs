using System.Collections.Concurrent;
using Compze.Tessaging.Endpoints;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Hosting;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Threading.Tasks;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;
using static Compze.Must.MustActions;
using Compze.Tessaging.Tests.Infrastructure.Hosting;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Hosting;

public class Given_two_best_effort_endpoints : UniversalTestBase
{
   static readonly WaitTimeout HandlerTimeout = WaitTimeout.Seconds(30);

   readonly TemporaryEndpointRegistry _registry = new();

   readonly IEndpointHost _host;
   readonly BestEffortEndpoint _publisherEndpoint;
   readonly IThreadGate _subscriberBestEffortTeventHandlerGate = IThreadGate.NewOpen(HandlerTimeout, "subscriberBestEffortTeventHandler");
   readonly ConcurrentQueue<IPriceTevent.Quoted> _receivedBestEffortTevents = new();

   public Given_two_best_effort_endpoints()
   {
      _host = EndpointHost.Production.Create(() => TestEnv.DIContainer.CreateTestingContainerBuilder(),
                                             MatrixBestEffortEnvironment.WithRegistryParticipation(_registry.Registry));

      _publisherEndpoint = _host.RegisterEndpoint(new PublisherEndpointDeclaration());
      _host.RegisterEndpoint(new SubscriberEndpointDeclaration(this));
   }

   class PublisherEndpointDeclaration : BestEffortEndpointDeclaration<PublisherEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "BestEffortPublisherEndpoint";
      public static EndpointId Id { get; } = new(Guid.Parse("6D0A3A3E-59C8-4B0B-9E51-2F47A68D31C4"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override IReadOnlyList<EndpointId> RequiredPeers => [SubscriberEndpointDeclaration.Id];
   }

   class SubscriberEndpointDeclaration : BestEffortEndpointDeclaration<SubscriberEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "BestEffortSubscriberEndpoint";
      public static EndpointId Id { get; } = new(Guid.Parse("A4C1F7D2-8B35-49E0-B6A9-5D21C30E79F8"));

      readonly Given_two_best_effort_endpoints _specification;
      internal SubscriberEndpointDeclaration(Given_two_best_effort_endpoints specification) => _specification = specification;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle) => handle
         .ForTevent((IPriceTevent.Quoted tevent) =>
          {
             _specification._receivedBestEffortTevents.Enqueue(tevent);
             _specification._subscriberBestEffortTeventHandlerGate.AwaitPassThrough();
          });
   }

   protected override async Task InitializeAsyncInternal() => await _host.StartAsync().caf();

   protected override async Task DisposeAsyncInternal()
   {
      await _host.DisposeAsync().caf();
      _registry.Dispose();
   }

   [PCT] public async Task a_best_effort_tevent_published_on_one_endpoint_is_handled_on_the_other()
   {
      PublishSynchronouslyInTransaction(new SampleBestEffortTevent { SequenceNumber = 1 });

      await _subscriberBestEffortTeventHandlerGate.AwaitPassedThroughCountEqualToAsync(1);
      _receivedBestEffortTevents.Single().SequenceNumber.Must().Be(1);
   }

   [PCT] public async Task publishing_a_tevent_declaring_the_exactly_once_contract_fails_loud_naming_the_missing_delivery_leg() =>
      (await InvokingAsync(async () => await PublishInTransactionAsync(new SampleExactlyOnceTevent()))
        .Must().ThrowAsync<Exception>()).Which.Message.Must().Contain("Its type requires exactly-once delivery");

   [PCT] public void publishing_a_tevent_declaring_the_exactly_once_contract_through_the_synchronous_publish_fails_loud_naming_the_missing_delivery_leg() =>
      Invoking(() => PublishSynchronouslyInTransaction(new SampleExactlyOnceTevent()))
        .Must().Throw<Exception>().Which.Message.Must().Contain("Its type requires exactly-once delivery");

   [PCT] public async Task registering_a_handler_for_a_tevent_declaring_the_exactly_once_contract_fails_at_build()
   {
      await using var host = EndpointHost.Production.Create(() => TestEnv.DIContainer.CreateTestingContainerBuilder(), MatrixBestEffortEnvironment.WithoutTopology());
      Invoking(() => host.RegisterEndpoint(new ExactlyOnceSubscriptionEndpointDeclaration()))
        .Must().Throw<Exception>().Which.Message.Must().Contain("A best-effort endpoint cannot handle or observe tessage types that require exactly-once delivery");
   }

   [PCT] public async Task registering_a_transaction_ignoring_handler_for_a_tevent_declaring_the_exactly_once_contract_fails_at_build()
   {
      await using var host = EndpointHost.Production.Create(() => TestEnv.DIContainer.CreateTestingContainerBuilder(), MatrixBestEffortEnvironment.WithoutTopology());
      Invoking(() => host.RegisterEndpoint(new ExactlyOnceObservationEndpointDeclaration()))
        .Must().Throw<Exception>().Which.Message.Must().Contain("A best-effort endpoint cannot handle or observe tessage types that require exactly-once delivery");
   }

   [PCT] public async Task registering_a_handler_for_a_tommand_declaring_the_exactly_once_contract_fails_at_build()
   {
      await using var host = EndpointHost.Production.Create(() => TestEnv.DIContainer.CreateTestingContainerBuilder(), MatrixBestEffortEnvironment.WithoutTopology());
      Invoking(() => host.RegisterEndpoint(new ExactlyOnceTommandHandlerEndpointDeclaration()))
        .Must().Throw<Exception>().Which.Message.Must().Contain("A best-effort endpoint cannot handle or observe tessage types that require exactly-once delivery");
   }

   [PCT] public async Task building_an_endpoint_without_a_transport_protocol_fails_loud_naming_the_missing_declaration()
   {
      await using var host = EndpointHost.Production.Create(() => TestEnv.DIContainer.CreateTestingContainerBuilder(), new MissingTransportEnvironment());
      Invoking(() => host.RegisterEndpoint(new MissingTransportEndpointDeclaration()))
        .Must().Throw<Exception>().Which.Message.Must().Contain("The endpoint declares no transport protocol");
   }

   class ExactlyOnceSubscriptionEndpointDeclaration : BestEffortEndpointDeclaration<ExactlyOnceSubscriptionEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "ExactlyOnceSubscriptionOnABestEffortEndpoint";
      public static EndpointId Id { get; } = new(Guid.Parse("00ABB329-30C5-41BF-BB12-5684C59D6FE9"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void Declare(BestEffortEndpointBuilder endpoint) =>
         endpoint.RegisterTessageBusHandlers(handle => handle.ExactlyOnceTevents.ForTevent((ISampleTevent.RequiringExactlyOnceDelivery _) => Task.CompletedTask));
   }

   class ExactlyOnceObservationEndpointDeclaration : BestEffortEndpointDeclaration<ExactlyOnceObservationEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "ExactlyOnceObservationOnABestEffortEndpoint";
      public static EndpointId Id { get; } = new(Guid.Parse("7B4B44F9-8873-49A0-B5C7-4E66A01726BF"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void ObserveTevents(ITeventObservationRegistrar observe) => observe.ForTevent((ISampleTevent.RequiringExactlyOnceDelivery _) => {});
   }

   class ExactlyOnceTommandHandlerEndpointDeclaration : BestEffortEndpointDeclaration<ExactlyOnceTommandHandlerEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "ExactlyOnceTommandHandlerOnABestEffortEndpoint";
      public static EndpointId Id { get; } = new(Guid.Parse("88459CC0-4099-4BE0-9D23-5BAAECEEDB61"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void Declare(BestEffortEndpointBuilder endpoint) =>
         endpoint.RegisterTessageBusHandlers(handle => handle.ExactlyOnceTommands.ForTommand((SampleExactlyOnceTommand _) => Task.CompletedTask));
   }

   class MissingTransportEndpointDeclaration : BestEffortEndpointDeclaration<MissingTransportEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "BestEffortEndpointWithoutATransportProtocol";
      public static EndpointId Id { get; } = new(Guid.Parse("3C1FD1F9-C52E-455F-97D8-1F409D83F84B"));
   }

   class MissingTransportEnvironment : IEndpointEnvironment
   {
      public void Configure(EndpointBuilder endpointBuilder) {}

      public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) {}
   }

   void PublishSynchronouslyInTransaction(ITevent tevent) =>
      _publisherEndpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWork(unitOfWork =>
                                                                                                      unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(tevent));

   async Task PublishInTransactionAsync(ITevent tevent) =>
      await _publisherEndpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWorkAsync(async unitOfWork =>
                                                                                                 await unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(tevent));

   protected internal interface ISampleTevent : ITevent
   {
      interface RequiringExactlyOnceDelivery : ISampleTevent, IExactlyOnceTevent;
   }

   protected internal class SampleExactlyOnceTevent : ISampleTevent.RequiringExactlyOnceDelivery
   {
      public TessageId Id { get; } = TessageId.New();
   }

   protected internal class SampleExactlyOnceTommand : Remotable.ExactlyOnce.Tommand;
}
