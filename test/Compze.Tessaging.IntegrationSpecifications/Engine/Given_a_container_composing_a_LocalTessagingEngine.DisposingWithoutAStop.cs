using System.Transactions;
using Compze.DependencyInjection;
using Compze.Internals.Contracts;
using Compze.Must;
using Compze.Tessaging.Engine;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tessaging.IntegrationSpecifications.InProcess;
using Compze.Threading;
using Compze.Threading.Testing;
using static Compze.Must.MustActions;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Engine;

///<summary>Container disposal requires the application to stop the engine first. It fails if the engine is still running.</summary>
public partial class Given_a_container_composing_a_LocalTessagingEngine
{
   ///<summary>Each observation takes two seconds, and the disposal begins once the first is under way, so the other four are still<br/>
   /// queued when the disposal reaches the observers.</summary>
   public class when_the_container_is_disposed_without_stopping_the_engine_while_an_async_observer_still_has_published_tevents_to_observe : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly IThreadGate _observerCalls = IThreadGate.NewOpen(WaitTimeout.Seconds(30), nameof(_observerCalls));
      readonly DisposalRecorder _preEngineComponent;
      Exception _disposalFailure = null!;

      public when_the_container_is_disposed_without_stopping_the_engine_while_an_async_observer_still_has_published_tevents_to_observe()
      {
         ComposeContainerWithEngine(components => components.Register(Singleton.For<DisposalRecorder>().CreatedBy(() => new DisposalRecorder())),
                                    engine => engine.ObserveTevents(observe => observe.ForTevent(async (IMyNumberTevent.Published _) =>
                                    {
                                       await _observerCalls.AwaitPassThroughAsync();
                                       await Task.Delay(TimeSpan.FromSeconds(2));
                                    })));
         _preEngineComponent = Container.RootResolver.Resolve<DisposalRecorder>();
         for(var sequenceNumber = 1; sequenceNumber <= 5; sequenceNumber++)
         {
            var publishedTevent = new MyNumberedTevent(sequenceNumber);
            Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(publishedTevent));
         }
      }

      protected override async Task InitializeAsyncInternal()
      {
         await _observerCalls.AwaitPassedThroughCountEqualToAsync(1);
         _disposalFailure = (await InvokingAsync(DisposeContainerAsync).Must().ThrowAsync<Exception>()).Which;
      }

      [PCT] public void the_disposal_throws_saying_that_the_engine_was_disposed_before_it_had_stopped() =>
         _disposalFailure.ToString().Must().Contain("was disposed before it had stopped");

      [PCT] public void the_disposal_throws_saying_to_stop_the_engine_first() =>
         _disposalFailure.ToString().Must().Contain($"Stop it first, with {nameof(ILocalTessagingEngine)}.{nameof(ILocalTessagingEngine.StopAsync)}");

      [PCT] public void the_disposal_throws_saying_that_tevent_observations_the_observers_had_yet_to_make_were_dropped() =>
         _disposalFailure.ToString().Must().Contain("tevent observations its observers had yet to make were dropped");

      [PCT] public void the_container_disposes_a_component_created_before_the_engine_all_the_same() =>
         _preEngineComponent.IsDisposed.Must().BeTrue();
   }

   public class when_the_container_is_disposed_after_publishing_but_before_commit : Given_a_container_composing_a_LocalTessagingEngine
   {
      bool _cleanupRan;
      InvalidOperationException _failureAfterCommit = null!;

      public when_the_container_is_disposed_after_publishing_but_before_commit() => ComposeContainerWithEngine(_ => {});

      protected override async Task InitializeAsyncInternal()
      {
         _failureAfterCommit = (await InvokingAsync(() => Container.ScopeFactory.ExecuteUnitOfWorkAsync(async unitOfWork =>
         {
            await unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(new MyNumberedTevent(1));
            unitOfWork.OnCompleted(() => _cleanupRan = true);
            (await InvokingAsync(DisposeContainerAsync).Must().ThrowAsync<InvalidOperationException>()).Which.Message.Must().Contain("was disposed before it had stopped");
         })).Must().ThrowAsync<InvalidOperationException>()).Which;
      }

      [PCT] public void the_unit_of_work_reports_the_committed_tevent_that_can_no_longer_be_observed() =>
         _failureAfterCommit.Message.Must().Contain("no observer will observe").Contain(nameof(MyNumberedTevent));

      [PCT] public void cleanup_registered_after_publishing_still_runs() => _cleanupRan.Must().BeTrue();
   }

   ///<summary>The container disposes a component created after the engine before the engine. While it does, it rejects new scopes, which observers<br/>
   /// need, and the engine doesn't know yet that it is being disposed.</summary>
   public class when_an_observers_turn_to_observe_comes_after_the_containers_disposal_has_begun_and_before_it_reaches_the_engine : Given_a_container_composing_a_LocalTessagingEngine
   {
      ///<summary>How long the disposal of the component gives the observer to get rid of its tevents. It mustn't, however long it gets.</summary>
      static readonly TimeSpan InFlightWaitTimeout = TimeSpan.FromMilliseconds(250);

      readonly IThreadGate _observerCalls = IThreadGate.NewClosed(WaitTimeout.Seconds(30), nameof(_observerCalls));
      readonly List<int> _observedSequenceNumbers = [];
      ILocalTessagingEngine _engine = null!;
      Task _noTessagesInFlight = Task.CompletedTask;
      bool _noTessagesInFlightBeforeDisposalReachedEngine;
      Exception _disposalFailure = null!;

      public when_an_observers_turn_to_observe_comes_after_the_containers_disposal_has_begun_and_before_it_reaches_the_engine() =>
         ComposeContainerWithEngine(components => components.Register(Singleton.For<AsyncDisposalCallback>().CreatedBy(() => new AsyncDisposalCallback(ReleaseObserverAndAwaitItsTeventsAsync))),
                                    engine => engine.ObserveTevents(observe => observe.ForTevent(async (IMyNumberTevent.Published tevent) =>
                                    {
                                       await _observerCalls.AwaitPassThroughAsync();
                                       _observedSequenceNumbers.Add(tevent.SequenceNumber);
                                    })));

      protected override async Task InitializeAsyncInternal()
      {
         for(var sequenceNumber = 1; sequenceNumber <= 3; sequenceNumber++)
         {
            var publishedTevent = new MyNumberedTevent(sequenceNumber);
            await Container.ScopeFactory.ExecuteUnitOfWorkAsync(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(publishedTevent));
         }
         await _observerCalls.AwaitQueueLengthEqualToAsync(1);
         _engine = Container.RootResolver.Resolve<ILocalTessagingEngine>();
         Container.RootResolver.Resolve<AsyncDisposalCallback>();
         _disposalFailure = (await InvokingAsync(DisposeContainerAsync).Must().ThrowAsync<Exception>()).Which;
         await _noTessagesInFlight.WaitAsync(TimeSpan.FromSeconds(30));
      }

      async Task ReleaseObserverAndAwaitItsTeventsAsync()
      {
         _noTessagesInFlight = _engine.AwaitNoTessagesInFlightAsync();
         _observerCalls.Open();
         _noTessagesInFlightBeforeDisposalReachedEngine = await _noTessagesInFlight.CompletesWithinAsync(InFlightWaitTimeout);
      }

      [PCT] public void the_disposal_throws_saying_how_many_observations_were_dropped() =>
         _disposalFailure.ToString().Must().Contain("2 tevent observations its observers had yet to make were dropped");

      [PCT] public void the_observer_completes_the_call_under_way_and_observes_nothing_more() => _observedSequenceNumbers.Must().SequenceEqual([1]);

      [PCT] public void the_tevents_it_has_yet_to_observe_stay_in_flight_until_the_disposal_reaches_the_engine() =>
         _noTessagesInFlightBeforeDisposalReachedEngine.Must().BeFalse();
   }

   sealed class AsyncDisposalCallback : IAsyncDisposable
   {
      readonly Func<Task> _onDisposal;
      internal AsyncDisposalCallback(Func<Task> onDisposal) => _onDisposal = onDisposal;
      public async ValueTask DisposeAsync() => await _onDisposal();
   }

   ///<summary>The caller began the transaction itself, so no unit of work's runner can throw what fails after the commit: only the commit can.</summary>
   public class when_the_container_is_disposed_after_publishing_in_a_transaction_the_caller_began_and_before_its_commit : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly CompletionHandlerRegisteringParticipant _participant = new();
      bool _handlerRegisteredAfterPublishingRan;
      TransactionStatus _outcome;
      InvalidOperationException _failureOfTheCommit = null!;

      public when_the_container_is_disposed_after_publishing_in_a_transaction_the_caller_began_and_before_its_commit() => ComposeContainerWithEngine(_ => {});

      protected override async Task InitializeAsyncInternal()
      {
         using var callersTransaction = new CommittableTransaction();
         using(var ambient = new TransactionScope(callersTransaction, TransactionScopeAsyncFlowOption.Enabled))
         {
            await PublishAsync();
            ambient.Complete();
         }
         callersTransaction.TransactionCompleted += (_, completion) =>
         {
            _handlerRegisteredAfterPublishingRan = true;
            _outcome = completion.Transaction._assert().NotNull().TransactionInformation.Status;
         };
         _participant.EnlistIn(callersTransaction);
         (await InvokingAsync(DisposeContainerAsync).Must().ThrowAsync<InvalidOperationException>()).Which.Message.Must().Contain("was disposed before it had stopped");
         _failureOfTheCommit = Invoking(callersTransaction.Commit).Must().Throw<InvalidOperationException>().Which;
      }

      protected virtual async Task PublishAsync()
      {
         await using var scope = Container.ScopeFactory.BeginScope();
         await scope.Resolver.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(new MyNumberedTevent(1));
      }

      [PCT] public void the_commit_throws_naming_the_committed_tevent_that_can_no_longer_be_observed() =>
         _failureOfTheCommit.Message.Must().Contain("no observer will observe").Contain(nameof(MyNumberedTevent));

      [PCT] public void the_transaction_has_committed() => _outcome.Must().Be(TransactionStatus.Committed);

      [PCT] public void a_completion_handler_registered_after_publishing_still_runs() => _handlerRegisteredAfterPublishingRan.Must().BeTrue();

      [PCT] public void a_completion_handler_registered_as_the_transaction_prepares_such_as_that_of_a_connection_opened_then_still_runs() =>
         _participant.CompletionHandlerRan.Must().BeTrue();

      public class having_published_in_a_dependent_clone_of_the_transaction_that_has_been_disposed : when_the_container_is_disposed_after_publishing_in_a_transaction_the_caller_began_and_before_its_commit
      {
         protected override async Task PublishAsync()
         {
            using var dependentClone = Transaction.Current._assert().NotNull().DependentClone(DependentCloneOption.BlockCommitUntilComplete);
            using(var ambient = new TransactionScope(dependentClone, TransactionScopeAsyncFlowOption.Enabled))
            {
               await base.PublishAsync();
               ambient.Complete();
            }
            dependentClone.Complete();
         }

         [PCT] public void the_commit_throws_all_the_same() => _failureOfTheCommit.Message.Must().Contain("no observer will observe");

         [PCT] public void a_completion_handler_registered_after_publishing_still_runs_too() => _handlerRegisteredAfterPublishingRan.Must().BeTrue();
      }
   }

   ///<summary>Registers a handler of the transaction's completion only as the transaction prepares, as a connection does that a participant<br/>
   /// opens then, such as the outbox to write its rows.</summary>
   sealed class CompletionHandlerRegisteringParticipant : IEnlistmentNotification
   {
      Transaction? _transaction;
      internal bool CompletionHandlerRan { get; private set; }

      internal void EnlistIn(Transaction transaction)
      {
         _transaction = transaction;
         transaction.EnlistVolatile(this, EnlistmentOptions.EnlistDuringPrepareRequired);
      }

      public void Prepare(PreparingEnlistment preparingEnlistment)
      {
         _transaction._assert().NotNull().TransactionCompleted += (_, _) => CompletionHandlerRan = true;
         preparingEnlistment.Prepared();
      }

      public void Commit(Enlistment enlistment) => enlistment.Done();
      public void Rollback(Enlistment enlistment) => enlistment.Done();
      public void InDoubt(Enlistment enlistment) => enlistment.Done();
   }

   public class when_an_idle_engine_has_not_stopped : Given_a_container_composing_a_LocalTessagingEngine
   {
      public when_an_idle_engine_has_not_stopped()
      {
         ComposeContainerWithEngine(_ => {});
         Container.RootResolver.Resolve<ILocalTessagingEngine>();
      }

      [PCT] public void synchronous_disposal_throws_saying_to_stop_the_engine_first() =>
         Invoking(DisposeContainerSynchronously).Must().Throw<InvalidOperationException>().Which.Message.Must().Contain(nameof(ILocalTessagingEngine.StopAsync));

      [PCT] public async Task asynchronous_disposal_throws_saying_to_stop_the_engine_first() =>
         (await InvokingAsync(DisposeContainerAsync).Must().ThrowAsync<InvalidOperationException>()).Which.Message.Must().Contain(nameof(ILocalTessagingEngine.StopAsync));
   }

   class DisposalRecorder : IDisposable
   {
      public bool IsDisposed { get; private set; }
      public void Dispose() => IsDisposed = true;
   }
}
