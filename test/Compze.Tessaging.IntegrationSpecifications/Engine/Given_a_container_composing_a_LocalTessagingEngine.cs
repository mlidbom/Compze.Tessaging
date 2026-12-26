using System.Collections.Concurrent;
using System.Transactions;
using Compze.Abstractions;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.TransactionsBX.Testing;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Engine;
using Compze.Tessaging.Engine.Wiring;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Tests.Infrastructure.Wiring;
using Compze.Tests.Infrastructure;
using Compze.Tessaging.IntegrationSpecifications.InProcess;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;
using static Compze.Must.MustActions;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Engine;

public partial class Given_a_container_composing_a_LocalTessagingEngine : UniversalTestBase
{
   IDependencyInjectionContainer? _container;

   protected IDependencyInjectionContainer Container
   {
      get
      {
         State.Assert(_container != null, () => $"Compose the context's container first: call {nameof(ComposeContainerWithEngine)} in the nested context's constructor.");
         return _container;
      }
   }

   protected void ComposeContainerWithEngine(Action<ILocalTessagingEngineBuilder> engine) => ComposeContainerWithEngine(_ => {}, engine);

   protected void ComposeContainerWithEngine(Action<IComponentRegistrar> components, Action<ILocalTessagingEngineBuilder> engine)
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      components(builder.Registrar);
      builder.Registrar.LocalTessagingEngine(engine);
      _container = builder.Build();
   }

   bool _isContainerDisposedByContext;

   protected void DisposeContainerSynchronously()
   {
      _isContainerDisposedByContext = true;
      Container.Dispose();
   }

   protected async Task DisposeContainerAsync()
   {
      _isContainerDisposedByContext = true;
      await Container.DisposeAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      if(_container != null && !_isContainerDisposedByContext) await _container.StopEngineAndDisposeAsync();
   }

   public class after_publishing_an_unwrapped_tevent_through_the_unit_of_work_tevent_publisher : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly List<IGreetingTevent.Requested> _baseInterfaceDeliveries = [];
      readonly List<IPublisherTevent<IGreetingTevent.Requested>> _wrappedBaseInterfaceDeliveries = [];
      readonly List<IWeatherTevent.Changed> _unrelatedInterfaceDeliveries = [];
      readonly SpecialGreetingRequestedTevent _publishedTevent = new();
      readonly int _publishingThreadId;
      int _handlingThreadId;

      public after_publishing_an_unwrapped_tevent_through_the_unit_of_work_tevent_publisher()
      {
         ComposeContainerWithEngine(engine => engine.RegisterTessageBusHandlers(handle => handle.BestEffortTevents
            .ForTevent((IGreetingTevent.Requested tevent) =>
             {
                _baseInterfaceDeliveries.Add(tevent);
                _handlingThreadId = Environment.CurrentManagedThreadId;
             })
            .ForTevent((IPublisherTevent<IGreetingTevent.Requested> wrappedTevent) => _wrappedBaseInterfaceDeliveries.Add(wrappedTevent))
            .ForTevent((IWeatherTevent.Changed tevent) => _unrelatedInterfaceDeliveries.Add(tevent))));

         _publishingThreadId = Environment.CurrentManagedThreadId;
         Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(_publishedTevent));
      }

      [PCT] public void the_subscriber_to_a_base_interface_of_the_published_tevents_type_receives_the_published_tevent() => _baseInterfaceDeliveries.Single().Must().ReferenceEqual(_publishedTevent);
      [PCT] public void the_subscriber_to_the_wrapper_of_that_base_interface_receives_the_auto_created_wrapper_wrapping_the_published_tevent() => _wrappedBaseInterfaceDeliveries.Single().Tevent.Must().ReferenceEqual(_publishedTevent);
      [PCT] public void the_subscriber_runs_synchronously_on_the_publishing_thread() => _handlingThreadId.Must().Be(_publishingThreadId);
      [PCT] public void the_subscriber_to_an_unrelated_tevent_interface_receives_nothing() => _unrelatedInterfaceDeliveries.Must().BeEmpty();
   }

   public class after_publishing_a_tevent_that_handlers_of_its_type_its_base_type_and_that_base_types_wrapper_were_registered_for_in_alternation : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly List<string> _handlerInvocationOrder = [];

      public after_publishing_a_tevent_that_handlers_of_its_type_its_base_type_and_that_base_types_wrapper_were_registered_for_in_alternation()
      {
         ComposeContainerWithEngine(engine => engine.RegisterTessageBusHandlers(handle => handle.BestEffortTevents
            .ForTevent((IGreetingTevent.Requested _) => _handlerInvocationOrder.Add("first, for the base type"))
            .ForTevent((IGreetingTevent.SpeciallyRequested _) => _handlerInvocationOrder.Add("second, for the tevent's type"))
            .ForTevent((IPublisherTevent<IGreetingTevent.Requested> _) => _handlerInvocationOrder.Add("third, for the base type's wrapper"))
            .ForTevent((IGreetingTevent.Requested _) => _handlerInvocationOrder.Add("fourth, for the base type again"))));

         Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(new SpecialGreetingRequestedTevent()));
      }

      [PCT] public void every_handler_runs_in_the_order_it_was_registered() =>
         _handlerInvocationOrder.Must().SequenceEqual(["first, for the base type", "second, for the tevent's type", "third, for the base type's wrapper", "fourth, for the base type again"]);
   }

   public class when_best_effort_and_exactly_once_subscriptions_are_registered_in_alternation : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly List<string> _handled = [];

      public when_best_effort_and_exactly_once_subscriptions_are_registered_in_alternation() =>
         ComposeContainerWithEngine(engine => engine.RegisterTessageBusHandlers(handle =>
         {
            handle.BestEffortTevents.ForTevent((IRemotableTevent _) => _handled.Add("first broad subscription"));
            handle.ExactlyOnceTevents.ForTevent((IExactlyOnceTevent _) =>
            {
               _handled.Add("exactly-once subscription");
               return Task.CompletedTask;
            });
            handle.BestEffortTevents.ForTevent((IRemotableTevent _) => _handled.Add("last broad subscription"));
         }));

      [PCT] public async Task publishing_an_exactly_once_tevent_runs_all_matching_handlers_in_registration_order()
      {
         await Container.RootResolver.Resolve<IIndependentTeventPublisher>().PublishAsync(new ExactlyOnceTevent());
         _handled.Must().SequenceEqual(["first broad subscription", "exactly-once subscription", "last broad subscription"]);
      }

      sealed class ExactlyOnceTevent : IExactlyOnceTevent
      {
         public TessageId Id { get; } = TessageId.New();
      }
   }

   public class after_publishing_a_tevent_inside_a_transaction_that_rolls_back : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly List<IGreetingTevent.Requested> _subscriberDeliveries = [];
      readonly List<IGreetingTevent.Requested> _observations = [];
      readonly SpecialGreetingRequestedTevent _publishedTevent = new();

      public after_publishing_a_tevent_inside_a_transaction_that_rolls_back()
      {
         ComposeContainerWithEngine(engine => engine
            .RegisterTessageBusHandlers(handle => handle.BestEffortTevents.ForTevent((IGreetingTevent.Requested tevent) => _subscriberDeliveries.Add(tevent)))
            .ObserveTevents(observe => observe.ForTevent((IGreetingTevent.Requested tevent) => _observations.Add(tevent))));

         Invoking(() => Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork =>
                       {
                          Transaction.Current!.FailOnPrepare();
                          unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(_publishedTevent);
                       }))
                      .Must().Throw<TransactionAbortedException>();
      }

      [PCT] public void the_subscriber_received_the_tevent_inside_the_doomed_transaction() => _subscriberDeliveries.Single().Must().ReferenceEqual(_publishedTevent);
      //Deterministic without any waiting: a tevent is queued for its observers only when its publishing unit of work commits, and this one never did.
      [PCT] public void the_observer_observed_nothing_because_observers_observe_committed_facts_only() => _observations.Must().BeEmpty();
   }

   public class after_publishing_a_tevent_that_an_observer_observes : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly List<IGreetingTevent.Requested> _observedTevents = [];
      readonly IThreadGate _observerGate = IThreadGate.NewOpen(WaitTimeout.Seconds(10), nameof(_observerGate));
      readonly SpecialGreetingRequestedTevent _publishedTevent = new();
      bool _wasObservedInlineDuringPublication;

      [ThreadStatic] static bool _isPublishingOnCurrentThread;

      public after_publishing_a_tevent_that_an_observer_observes()
      {
         ComposeContainerWithEngine(engine => engine
            .ObserveTevents(observe => observe.ForTevent((IGreetingTevent.Requested tevent) =>
             {
                _observedTevents.Add(tevent);
                _wasObservedInlineDuringPublication = _isPublishingOnCurrentThread;
                _observerGate.AwaitPassThrough();
             })));

         _isPublishingOnCurrentThread = true;
         try
         {
            Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(_publishedTevent));
         }
         finally
         {
            _isPublishingOnCurrentThread = false;
         }
      }

      protected override async Task InitializeAsyncInternal() => await _observerGate.AwaitPassedThroughCountEqualToAsync(1);

      [PCT] public void the_observer_observes_the_committed_tevent() => _observedTevents.Single().Must().ReferenceEqual(_publishedTevent);
      [PCT] public void the_observer_runs_off_the_publishing_thread() => _wasObservedInlineDuringPublication.Must().BeFalse();
   }

   public class after_publishing_five_numbered_tevents_in_five_consecutive_units_of_work : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly List<int> _observedSequenceNumbers = [];
      readonly IThreadGate _observerGate = IThreadGate.NewOpen(WaitTimeout.Seconds(10), nameof(_observerGate));

      public after_publishing_five_numbered_tevents_in_five_consecutive_units_of_work()
      {
         ComposeContainerWithEngine(engine => engine
            .ObserveTevents(observe => observe.ForTevent((INumberTevent.Published tevent) =>
             {
                _observedSequenceNumbers.Add(tevent.SequenceNumber);
                _observerGate.AwaitPassThrough();
             })));

         for(var sequenceNumber = 1; sequenceNumber <= 5; sequenceNumber++)
         {
            var publishedTevent = new NumberedTevent(sequenceNumber);
            Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(publishedTevent));
         }
      }

      protected override async Task InitializeAsyncInternal() => await _observerGate.AwaitPassedThroughCountEqualToAsync(5);

      [PCT] public void the_observer_observes_them_in_publish_order_because_observation_dispatch_is_per_observer_FIFO() =>
         _observedSequenceNumbers.Must().SequenceEqual([1, 2, 3, 4, 5]);
   }

   public class after_publishing_five_numbered_tevents_to_an_async_observer_that_awaits_longer_the_earlier_the_tevent : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly ConcurrentQueue<int> _observedSequenceNumbers = [];
      readonly IThreadGate _observerGate = IThreadGate.NewOpen(WaitTimeout.Seconds(10), nameof(_observerGate));

      public after_publishing_five_numbered_tevents_to_an_async_observer_that_awaits_longer_the_earlier_the_tevent()
      {
         //The earlier the tevent, the longer the observer waits before it records it. So if observations ran concurrently, the
         //tevents would be recorded in reverse order.
         ComposeContainerWithEngine(engine => engine
            .ObserveTevents(observe => observe.ForTevent(async (INumberTevent.Published tevent) =>
             {
                await Task.Delay(TimeSpan.FromMilliseconds((6 - tevent.SequenceNumber) * 20));
                _observedSequenceNumbers.Enqueue(tevent.SequenceNumber);
                await _observerGate.AwaitPassThroughAsync();
             })));

         for(var sequenceNumber = 1; sequenceNumber <= 5; sequenceNumber++)
         {
            var publishedTevent = new NumberedTevent(sequenceNumber);
            Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(publishedTevent));
         }
      }

      protected override async Task InitializeAsyncInternal() => await _observerGate.AwaitPassedThroughCountEqualToAsync(5);

      [PCT] public void the_observer_observes_them_in_publish_order_because_its_queue_awaits_each_observation_before_taking_the_next() =>
         _observedSequenceNumbers.Must().SequenceEqual([1, 2, 3, 4, 5]);
   }

   public class after_stopping_the_engine_while_an_async_observer_still_has_published_tevents_to_observe : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly ConcurrentQueue<int> _observedSequenceNumbers = [];
      int[] _observationsAtStopCompletion = [];

      public after_stopping_the_engine_while_an_async_observer_still_has_published_tevents_to_observe()
      {
         ComposeContainerWithEngine(engine => engine
            .ObserveTevents(observe => observe.ForTevent(async (INumberTevent.Published tevent) =>
             {
                await Task.Delay(TimeSpan.FromMilliseconds(50));
                _observedSequenceNumbers.Enqueue(tevent.SequenceNumber);
             })));

         for(var sequenceNumber = 1; sequenceNumber <= 5; sequenceNumber++)
         {
            var publishedTevent = new NumberedTevent(sequenceNumber);
            Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(publishedTevent));
         }
      }

      protected override async Task InitializeAsyncInternal()
      {
         await Container.RootResolver.Resolve<ILocalTessagingEngine>().StopAsync();
         _observationsAtStopCompletion = [.._observedSequenceNumbers];
      }

      [PCT] public void every_tevent_published_before_the_stop_has_been_observed_when_the_stop_completes() =>
         _observationsAtStopCompletion.Must().SequenceEqual([1, 2, 3, 4, 5]);

      [PCT] public void publishing_afterwards_throws_stating_that_the_engine_has_stopped() =>
         Invoking(() => Container.RootResolver.Resolve<IIndependentTeventPublisher>().Publish(new NumberedTevent(6)))
            .Must().Throw<Exception>()
            .Which.Message.Must().Contain("has stopped");
   }

   public class after_awaiting_no_tessages_in_flight_while_an_async_observer_still_has_published_tevents_to_observe : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly ConcurrentQueue<int> _observedSequenceNumbers = [];
      int[] _observationsAtWaitCompletion = [];
      int[] _observationsAtSecondWaitCompletion = [];

      public after_awaiting_no_tessages_in_flight_while_an_async_observer_still_has_published_tevents_to_observe()
      {
         ComposeContainerWithEngine(engine => engine
            .ObserveTevents(observe => observe.ForTevent(async (INumberTevent.Published tevent) =>
             {
                await Task.Delay(TimeSpan.FromMilliseconds(50));
                _observedSequenceNumbers.Enqueue(tevent.SequenceNumber);
             })));

         for(var sequenceNumber = 1; sequenceNumber <= 5; sequenceNumber++) Publish(new NumberedTevent(sequenceNumber));
      }

      protected override async Task InitializeAsyncInternal()
      {
         var engine = Container.RootResolver.Resolve<ILocalTessagingEngine>();
         await engine.AwaitNoTessagesInFlightAsync();
         _observationsAtWaitCompletion = [.._observedSequenceNumbers];

         Publish(new NumberedTevent(6));
         await engine.AwaitNoTessagesInFlightAsync();
         _observationsAtSecondWaitCompletion = [.._observedSequenceNumbers];
      }

      void Publish(NumberedTevent tevent) => Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(tevent));

      [PCT] public void every_tevent_published_before_the_wait_has_been_observed_when_the_wait_completes() =>
         _observationsAtWaitCompletion.Must().SequenceEqual([1, 2, 3, 4, 5]);

      [PCT] public void the_engine_goes_on_running_so_a_tevent_published_afterwards_is_observed_too() =>
         _observationsAtSecondWaitCompletion.Must().SequenceEqual([1, 2, 3, 4, 5, 6]);
   }

   public class after_stopping_the_engine_while_an_async_observer_still_has_published_tevents_to_observe_and_then_disposing_the_container_synchronously : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly DisposalThreadRecorder _preEngineComponent;
      int _disposingThreadId;

      public after_stopping_the_engine_while_an_async_observer_still_has_published_tevents_to_observe_and_then_disposing_the_container_synchronously()
      {
         ComposeContainerWithEngine(components => components.Register(Singleton.For<DisposalThreadRecorder>().CreatedBy(() => new DisposalThreadRecorder())),
                                    engine => engine.ObserveTevents(observe => observe.ForTevent(async (INumberTevent.Published _) => await Task.Delay(TimeSpan.FromMilliseconds(50)))));

         //Created before the engine's components, so the container disposes it after them.
         _preEngineComponent = Container.RootResolver.Resolve<DisposalThreadRecorder>();
         for(var sequenceNumber = 1; sequenceNumber <= 5; sequenceNumber++)
         {
            var publishedTevent = new NumberedTevent(sequenceNumber);
            Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(publishedTevent));
         }
      }

      protected override async Task InitializeAsyncInternal()
      {
         await Container.RootResolver.Resolve<ILocalTessagingEngine>().StopAsync();
         _disposingThreadId = Environment.CurrentManagedThreadId;
         DisposeContainerSynchronously();
      }

      [PCT] public void the_container_disposes_a_component_created_before_the_engine_on_the_thread_that_disposes_the_container() =>
         _preEngineComponent.DisposedOnThreadId.Must().Be(_disposingThreadId);

      class DisposalThreadRecorder : IDisposable
      {
         public int? DisposedOnThreadId { get; private set; }
         public void Dispose() => DisposedOnThreadId = Environment.CurrentManagedThreadId;
      }
   }

   public class after_publishing_a_tevent_when_the_first_of_two_observers_throws : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly List<IGreetingTevent.Requested> _subscriberDeliveries = [];
      readonly List<IGreetingTevent.Requested> _secondObserverObservations = [];
      readonly IThreadGate _secondObserverGate = IThreadGate.NewOpen(WaitTimeout.Seconds(10), nameof(_secondObserverGate));
      readonly SpecialGreetingRequestedTevent _publishedTevent = new();

      public after_publishing_a_tevent_when_the_first_of_two_observers_throws()
      {
         ComposeContainerWithEngine(engine => engine
            .RegisterTessageBusHandlers(handle => handle.BestEffortTevents.ForTevent((IGreetingTevent.Requested tevent) => _subscriberDeliveries.Add(tevent)))
            .ObserveTevents(observe => observe
               .ForTevent((IGreetingTevent.Requested _) => throw new Exception("thrown by the first observer"))
               .ForTevent((IGreetingTevent.Requested tevent) =>
                {
                   _secondObserverObservations.Add(tevent);
                   _secondObserverGate.AwaitPassThrough();
                })));

         Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(_publishedTevent));
      }

      protected override async Task InitializeAsyncInternal() => await _secondObserverGate.AwaitPassedThroughCountEqualToAsync(1);

      [PCT] public void the_publish_completes_and_the_subscriber_receives_the_tevent() => _subscriberDeliveries.Single().Must().ReferenceEqual(_publishedTevent);
      [PCT] public void the_second_observer_still_observes_the_tevent() => _secondObserverObservations.Single().Must().ReferenceEqual(_publishedTevent);
   }

   public class after_publishing_a_tevent_through_the_independent_tevent_publisher_resolved_from_the_root : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly List<IGreetingTevent.Requested> _subscriberDeliveries = [];
      readonly SpecialGreetingRequestedTevent _publishedTevent = new();

      public after_publishing_a_tevent_through_the_independent_tevent_publisher_resolved_from_the_root()
      {
         ComposeContainerWithEngine(engine => engine.RegisterTessageBusHandlers(handle => handle.BestEffortTevents.ForTevent((IGreetingTevent.Requested tevent) => _subscriberDeliveries.Add(tevent))));
         Container.RootResolver.Resolve<IIndependentTeventPublisher>().Publish(_publishedTevent);
      }

      [PCT] public void the_subscriber_receives_the_published_tevent() => _subscriberDeliveries.Single().Must().ReferenceEqual(_publishedTevent);
   }

   public class the_independent_tevent_publisher : Given_a_container_composing_a_LocalTessagingEngine
   {
      public the_independent_tevent_publisher() => ComposeContainerWithEngine(_ => {});

      [PCT] public void throws_when_called_from_within_an_ambient_transaction() =>
         Invoking(() =>
                 {
                    using var transactionScope = new TransactionScope();
                    Container.RootResolver.Resolve<IIndependentTeventPublisher>().Publish(new SpecialGreetingRequestedTevent());
                 })
                .Must().Throw<Exception>()
                .Which.Message.Must().Contain("ambient transaction");
   }

   public class the_unit_of_work_tevent_publisher : Given_a_container_composing_a_LocalTessagingEngine
   {
      public the_unit_of_work_tevent_publisher() => ComposeContainerWithEngine(_ => {});

      [PCT] public void throws_when_publishing_outside_an_ambient_transaction() =>
         Container.ScopeFactory.ExecuteInIsolatedScope(scope =>
            Invoking(() => scope.Resolve<IUnitOfWorkTeventPublisher>().Publish(new SpecialGreetingRequestedTevent()))
                          .Must().Throw<Exception>()
                          .Which.Message.Must().Contain("ambient transaction"));
   }

   public class composing_a_second_engine_into_the_same_container : Given_a_container_composing_a_LocalTessagingEngine
   {
      [PCT] public void explodes_stating_exactly_one_engine_per_container()
      {
         var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
         builder.Registrar.LocalTessagingEngine(_ => {});
         Invoking(() => builder.Registrar.LocalTessagingEngine(_ => {}))
            .Must().Throw<Exception>()
            .Which.Message.Must().Contain("This container already has a LocalTessagingEngine. A container can have only one.");
      }
   }

   public class when_a_registration_callback_throws : Given_a_container_composing_a_LocalTessagingEngine
   {
      [PCT] public void its_registrar_rejects_further_registration_even_before_the_engine_is_built() =>
         ComposeContainerWithEngine(engine =>
         {
            IBestEffortTeventHandlerRegistrar escapedRegistrar = null!;
            Invoking(() => engine.RegisterTessageBusHandlers(handle =>
            {
               escapedRegistrar = handle.BestEffortTevents;
               throw new InvalidOperationException("Registration failed.");
            })).Must().Throw<InvalidOperationException>().Which.Message.Must().Be("Registration failed.");

            Invoking(() => escapedRegistrar.ForTevent((IGreetingTevent.Requested _) => {}))
               .Must().Throw<InvalidOperationException>().Which.Message.Must().Contain("The registrar can be used only inside the callback");
         });
   }

   public class a_registrar_held_beyond_its_declaration_callback : Given_a_container_composing_a_LocalTessagingEngine
   {
      IBestEffortTeventHandlerRegistrar _escapedRegistrar = null!;

      public a_registrar_held_beyond_its_declaration_callback() =>
         ComposeContainerWithEngine(engine => engine.RegisterTessageBusHandlers(handle => _escapedRegistrar = handle.BestEffortTevents));

      [PCT] public void explodes_when_used_stating_that_the_registrar_exists_only_inside_its_callback() =>
         Invoking(() => _escapedRegistrar.ForTevent((IGreetingTevent.Requested _) => {}))
            .Must().Throw<Exception>()
            .Which.Message.Must().Contain("The registrar can be used only inside the callback");
   }
}
