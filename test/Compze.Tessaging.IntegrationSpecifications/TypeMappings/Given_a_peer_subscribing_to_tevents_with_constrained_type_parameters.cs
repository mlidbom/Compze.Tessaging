using System.Collections.Concurrent;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Tests.Infrastructure;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;
using Compze.UnitOfWork;

// ReSharper disable InconsistentNaming for testing
#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.TypeMappings;

public class Given_a_peer_subscribing_to_tevents_with_constrained_type_parameters : UniversalTestBase
{
#pragma warning disable CA2213 // Disposed in DisposeAsyncInternal through the base lifecycle, which the analyzer cannot see
   readonly TestingEndpointHost _host;
#pragma warning restore CA2213
   readonly BestEffortEndpoint _publisher;
   readonly ConcurrentQueue<(Type Subscription, Type Tevent)> _received = [];
   readonly IThreadGate _handlerGate = IThreadGate.NewOpen(WaitTimeout.Seconds(10), nameof(_handlerGate));

   public Given_a_peer_subscribing_to_tevents_with_constrained_type_parameters()
   {
      _host = MatrixEndpointHost.Create();
      _publisher = _host.RegisterEndpoint(new Publisher());
      _host.RegisterEndpoint(new Subscriber(this));
   }

   protected override async Task InitializeAsyncInternal()
   {
      await _host.StartAsync();
      await _host.AwaitEndpointsHaveDiscoveredEachOtherAsync();
   }

   protected override async Task DisposeAsyncInternal() => await _host.DisposeAsync();

   [PCT] public async Task a_tevent_with_a_self_constrained_type_parameter_reaches_the_subscriptions_to_the_constrained_interface_and_to_a_supertype() =>
      await AssertReachesAsync(new SelfConstrainedTevent(),
                               typeof(ISelfConstrainedTevent<SelfConstrainedTevent>),
                               typeof(ISelfConstrainedTevent<ISelfConstrainedTevent<SelfConstrainedTevent>>),
                               typeof(IConstrainedTevent));

   [PCT] public async Task a_tevent_with_a_type_parameter_constrained_to_types_with_a_parameterless_constructor_reaches_the_subscriptions_to_the_constrained_interface_and_to_a_supertype() =>
      await AssertReachesAsync(new ConstructibleTevent(),
                               typeof(IConstructibleTevent<Invoice>),
                               typeof(IConstructibleTevent<Document>),
                               typeof(IConstrainedTevent));

   [PCT] public async Task a_tevent_with_a_type_parameter_whose_constraint_names_another_reaches_the_subscriptions_with_other_arguments_for_one_or_both() =>
      await AssertReachesAsync(new PairTevent(),
                               typeof(IPairTevent<Document, Invoice>),
                               typeof(IPairTevent<object, IPrinted>),
                               typeof(IConstrainedTevent));

   [PCT] public async Task a_tevent_with_an_array_as_type_argument_reaches_the_subscriptions_with_arrays_of_supertypes_of_its_element_type() =>
      await AssertReachesAsync(new InvoiceListTevent(),
                               typeof(IListTevent<Document[]>),
                               typeof(IListTevent<IPayable[]>),
                               typeof(IConstrainedTevent));

   [PCT] public async Task a_tevent_with_an_array_as_type_argument_reaches_the_subscription_with_a_collection_of_a_supertype_of_its_element_type() =>
      await AssertReachesAsync(new InvoiceCollectionTevent(),
                               typeof(IDocumentCollectionTevent<ICollection<Document>>),
                               typeof(IConstrainedTevent));

   async Task AssertReachesAsync(ITevent tevent, params Type[] subscriptions)
   {
      _publisher.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(tevent));
      await _handlerGate.AwaitPassedThroughCountEqualToAsync(subscriptions.Length);
      _received.Must().SequenceEqual(subscriptions.Select(subscription => (subscription, tevent.GetType())));
   }

   class Publisher : BestEffortEndpointDeclaration<Publisher>, IEndpointIdentity
   {
      public static string Name => "ConstrainedTeventPublisher";
      public static EndpointId Id { get; } = new(Guid.Parse("5E0D7A31-C94B-4F26-8B1E-D260F3A7C958"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();
   }

   class Subscriber(Given_a_peer_subscribing_to_tevents_with_constrained_type_parameters specification) : BestEffortEndpointDeclaration<Subscriber>, IEndpointIdentity
   {
      readonly Given_a_peer_subscribing_to_tevents_with_constrained_type_parameters _specification = specification;

      public static string Name => "ConstrainedTeventSubscriber";
      public static EndpointId Id { get; } = new(Guid.Parse("B7419C6E-2F85-4A0D-93D7-1C5E8A60F42B"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle) => handle
        .ForTevent((ISelfConstrainedTevent<SelfConstrainedTevent> tevent) => Record(tevent))
        .ForTevent((ISelfConstrainedTevent<ISelfConstrainedTevent<SelfConstrainedTevent>> tevent) => Record(tevent))
        .ForTevent((IConstructibleTevent<Invoice> tevent) => Record(tevent))
        .ForTevent((IConstructibleTevent<Document> tevent) => Record(tevent))
        .ForTevent((IPairTevent<Document, Invoice> tevent) => Record(tevent))
        .ForTevent((IPairTevent<object, IPrinted> tevent) => Record(tevent))
        .ForTevent((IListTevent<Document[]> tevent) => Record(tevent))
        .ForTevent((IListTevent<IPayable[]> tevent) => Record(tevent))
        .ForTevent((IDocumentCollectionTevent<ICollection<Document>> tevent) => Record(tevent))
        .ForTevent((IConstrainedTevent tevent) => Record(tevent));

      void Record<TSubscription>(TSubscription tevent) where TSubscription : ITevent
      {
         _specification._received.Enqueue((typeof(TSubscription), tevent.GetType()));
         _specification._handlerGate.AwaitPassThrough();
      }
   }
}
