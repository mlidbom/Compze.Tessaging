using System.Collections.Concurrent;
using Compze.Abstractions;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles
#pragma warning disable CA1724 // Type names should not match namespaces

namespace Compze.Tessaging.IntegrationSpecifications.EndpointLifecycle;

public class Given_an_exactly_once_endpoint_whose_placed_orders_are_observed : UniversalTestBase
{
   readonly TestingEndpointHost _host = MatrixEndpointHost.Create();
   readonly ExactlyOnceEndpoint _endpoint;
   readonly IThreadGate _observerGate = IThreadGate.NewOpen(WaitTimeout.Seconds(30), nameof(_observerGate));
   readonly IThreadGate _orderPlacementGate = IThreadGate.NewOpen(WaitTimeout.Seconds(30), nameof(_orderPlacementGate));
   readonly ConcurrentDictionary<EntityId, bool> _committedOrders = new();
   IIndependentLocalTypermediaNavigator _navigator = null!;

   public Given_an_exactly_once_endpoint_whose_placed_orders_are_observed() => _endpoint = _host.RegisterEndpoint(new OrdersEndpointDeclaration(this));

   protected override async Task InitializeAsyncInternal()
   {
      await _host.StartAsync();
      _navigator = _endpoint.ServiceLocator.Resolve<IIndependentLocalTypermediaNavigator>();
   }

   protected override async Task DisposeAsyncInternal()
   {
      _observerGate.Open();
      _orderPlacementGate.Open();
      await _host.DisposeAsync();
   }

   static string EndpointDescription => $"Endpoint '{OrdersEndpointDeclaration.Name}' ({OrdersEndpointDeclaration.Id})";

   Task PlaceOrderThroughNavigatorAsync(EntityId orderId) => _navigator.ExecuteAsync(new PlaceOrderTommand(orderId));

   void PlaceOrder(EntityId orderId, IUnitOfWorkResolver unitOfWork)
   {
      unitOfWork.OnCommittedSuccessfully(() => _committedOrders.TryAdd(orderId, true));
      unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(new OrderPlaced());
   }

   bool IsOrderCommitted(EntityId orderId) => _committedOrders.ContainsKey(orderId);

   public class after_it_stops : Given_an_exactly_once_endpoint_whose_placed_orders_are_observed
   {
      readonly EntityId _navigatorOrderId = EntityId.New();
      readonly EntityId _independentOrderId = EntityId.New();
      InvalidOperationException? _navigatorRejection;
      InvalidOperationException? _unitOfWorkRejection;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await _endpoint.StopAsync();

         try { await PlaceOrderThroughNavigatorAsync(_navigatorOrderId); }
         catch(InvalidOperationException rejection) { _navigatorRejection = rejection; }

         try { _endpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWork(unitOfWork => PlaceOrder(_independentOrderId, unitOfWork)); }
         catch(InvalidOperationException rejection) { _unitOfWorkRejection = rejection; }
      }

      [PCT] public void placing_an_order_through_its_local_navigator_is_rejected_naming_the_endpoint() =>
         _navigatorRejection.Must().NotBeNull().Actual.Message.Must().Contain(EndpointDescription);

      [PCT] public void placing_an_order_in_a_unit_of_work_of_its_own_is_rejected_naming_the_endpoint() =>
         _unitOfWorkRejection.Must().NotBeNull().Actual.Message.Must().Contain(EndpointDescription);

      [PCT] public void neither_order_is_committed() => _committedOrders.Must().BeEmpty();

      [PCT] public void the_observer_observes_neither_order() => _observerGate.Passed.Must().Be(0);
   }

   public class when_it_stops_while_a_unit_of_work_that_has_placed_an_order_has_not_committed : Given_an_exactly_once_endpoint_whose_placed_orders_are_observed
   {
      readonly EntityId _placedOrderId = EntityId.New();
      bool _wasStopCompletedDuringUnitOfWork;
      Exception? _unitOfWorkFailure;
      int _observationCountAtStop;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _orderPlacementGate.Close();
         var placeOrderTask = Task.Run(() => PlaceOrderThroughNavigatorAsync(_placedOrderId));
         await _orderPlacementGate.AwaitQueueLengthEqualToAsync(1);

         var stopTask = _endpoint.StopAsync();
         var observationCountAtStop = stopTask.ContinueWith(_ => _observerGate.Passed, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
         //Long enough for the stop to complete if it didn't wait for the unit of work.
         _wasStopCompletedDuringUnitOfWork = await stopTask.TryAwaitCompletionWithinAsync(TimeSpan.FromMilliseconds(500));
         _orderPlacementGate.Open();

         _unitOfWorkFailure = await GetFailureAsync(placeOrderTask);
         await stopTask;
         _observationCountAtStop = await observationCountAtStop;
      }

      static async Task<Exception?> GetFailureAsync(Task task)
      {
         await Task.WhenAny(task);
         return task.Exception?.InnerException;
      }

      [PCT] public void the_stop_does_not_complete_while_the_unit_of_work_is_held() => _wasStopCompletedDuringUnitOfWork.Must().BeFalse();

      [PCT] public void the_unit_of_work_does_not_fail() => _unitOfWorkFailure.Must().BeNull();

      [PCT] public void the_order_is_committed() => IsOrderCommitted(_placedOrderId).Must().BeTrue();

      [PCT] public void the_observer_has_observed_the_order_when_the_stop_completes() => _observationCountAtStop.Must().Be(1);
   }

   public class when_it_is_stopped_in_a_unit_of_work_that_has_placed_an_order : Given_an_exactly_once_endpoint_whose_placed_orders_are_observed
   {
      readonly EntityId _placedOrderId = EntityId.New();
      bool _wasStopFaultedSynchronously;
      string _stopFailureMessage = "";

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _endpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWork(unitOfWork =>
         {
            PlaceOrder(_placedOrderId, unitOfWork);
            var stopTask = _endpoint.StopAsync();
            _wasStopFaultedSynchronously = stopTask.IsFaulted;
            _stopFailureMessage = stopTask.Exception?.InnerException?.Message ?? "";
         });
      }

      [PCT] public void the_stop_has_failed_when_it_returns() => _wasStopFaultedSynchronously.Must().BeTrue();

      [PCT] public void its_failure_says_that_it_could_never_complete_as_it_would_wait_for_the_unit_of_work_it_runs_in() =>
         _stopFailureMessage.Must().Contain($"was called in a unit of work that has published or sent through endpoint '{OrdersEndpointDeclaration.Name}' ({OrdersEndpointDeclaration.Id}), so it could never complete");

      [PCT] public void the_endpoint_goes_on_running() => _endpoint.IsRunning.Must().BeTrue();

      [PCT] public void the_order_the_unit_of_work_placed_is_committed() => IsOrderCommitted(_placedOrderId).Must().BeTrue();
   }

   public class when_it_is_disposed_in_a_unit_of_work_that_has_placed_an_order : Given_an_exactly_once_endpoint_whose_placed_orders_are_observed
   {
      readonly EntityId _placedOrderId = EntityId.New();
      bool _wasDisposalFaultedSynchronously;
      string _disposalFailureMessage = "";

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _endpoint.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWork(unitOfWork =>
         {
            PlaceOrder(_placedOrderId, unitOfWork);
            var disposalTask = _endpoint.DisposeAsync().AsTask();
            _wasDisposalFaultedSynchronously = disposalTask.IsFaulted;
            _disposalFailureMessage = disposalTask.Exception?.InnerException?.Message ?? "";
         });
      }

      [PCT] public void the_disposal_has_failed_when_it_returns() => _wasDisposalFaultedSynchronously.Must().BeTrue();

      [PCT] public void its_failure_says_that_it_could_never_complete_as_it_would_wait_for_the_unit_of_work_it_runs_in() =>
         _disposalFailureMessage.Must().Contain($"was called in a unit of work that has published or sent through endpoint '{OrdersEndpointDeclaration.Name}' ({OrdersEndpointDeclaration.Id}), so it could never complete");

      [PCT] public void the_endpoint_goes_on_running() => _endpoint.IsRunning.Must().BeTrue();

      [PCT] public void the_order_the_unit_of_work_placed_is_committed() => IsOrderCommitted(_placedOrderId).Must().BeTrue();
   }

   void Place(PlaceOrderTommand tommand, IUnitOfWorkResolver unitOfWork)
   {
      PlaceOrder(tommand.OrderId, unitOfWork);
      _orderPlacementGate.AwaitPassThrough();
   }

   void Observe(IOrderTevent.IPlaced _) => _observerGate.AwaitPassThrough();

   class OrdersEndpointDeclaration : ExactlyOnceEndpointDeclaration<OrdersEndpointDeclaration>, IEndpointIdentity
   {
      readonly Given_an_exactly_once_endpoint_whose_placed_orders_are_observed _specification;
      internal OrdersEndpointDeclaration(Given_an_exactly_once_endpoint_whose_placed_orders_are_observed specification) => _specification = specification;

      public static string Name => "ObservedOrders";
      public static EndpointId Id { get; } = new(Guid.Parse("E4B7A2C1-58D3-4F6E-9A01-3C7D2B8E5F94"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void RegisterTypermediaTommandHandlers(ITypermediaTommandHandlerRegistrar handle) =>
         handle.ForTommand<PlaceOrderTommand>(_specification.Place);

      protected override void ObserveTevents(ITeventObservationRegistrar observe) =>
         observe.ForTevent<IOrderTevent.IPlaced>((placed, _) => _specification.Observe(placed));
   }

   sealed class PlaceOrderTommand(EntityId orderId) : StrictlyLocal.Tommands.StrictlyLocalTommand
   {
      internal EntityId OrderId { get; } = orderId;
   }

   public interface IOrderTevent : IExactlyOnceTevent
   {
      public interface IPlaced : IOrderTevent;
   }

   public class OrderPlaced : IOrderTevent.IPlaced
   {
      public TessageId Id { get; private set; } = TessageId.New();
   }
}
