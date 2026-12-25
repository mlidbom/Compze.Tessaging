using System.Collections.Concurrent;
using System.Transactions;
using Compze.DependencyInjection;
using Compze.Must;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tessaging.IntegrationSpecifications.InProcess;
using Compze.Tessaging.IntegrationSpecifications.Transactions;
using Compze.Threading;
using Compze.Threading.Tasks;
using Compze.Threading.Testing;
using static Compze.Must.MustActions;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Engine;

public partial class Given_a_container_composing_a_LocalTessagingEngine
{
   public class with_an_observer_of_numbered_tevents_composed_with_the_engine : Given_a_container_composing_a_LocalTessagingEngine
   {
      ConcurrentQueue<int> ComposedObserverSequenceNumbers { get; } = [];
      ConcurrentQueue<int> DynamicObserverSequenceNumbers { get; } = [];

      protected with_an_observer_of_numbered_tevents_composed_with_the_engine() =>
         ComposeContainerWithEngine(engine => engine.ObserveTevents(observe => observe.ForTevent((IMyNumberTevent.Published tevent) => ComposedObserverSequenceNumbers.Enqueue(tevent.SequenceNumber))));

      void CreateDynamicObserver() =>
         DynamicTeventObservers.ObserveTevents(observe => observe.ForTevent((IMyNumberTevent.Published tevent) => DynamicObserverSequenceNumbers.Enqueue(tevent.SequenceNumber)));

      Task PublishWithBlockedCommitAsync(int sequenceNumber, CommitBlockingPrepareParticipant heldCommit, Action? beforeCommit = null) =>
         Task.RunOnDedicatedThreadAsync(() => Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork =>
         {
            unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(new MyNumberedTevent(sequenceNumber));
            heldCommit.EnlistInAmbientTransaction();
            beforeCommit?.Invoke();
         }));

      public class when_a_dynamic_observer_is_created_while_the_commit_of_a_unit_of_work_that_published_tevent_1_is_under_way : with_an_observer_of_numbered_tevents_composed_with_the_engine
      {
         readonly CommitBlockingPrepareParticipant _heldCommit = new();

         protected Task PublishingUnitOfWork { get; private set; } = Task.CompletedTask;

         async Task RegisterObserverDuringCommitAndReleaseAsync(Action<CommitBlockingPrepareParticipant> end)
         {
            PublishingUnitOfWork = PublishWithBlockedCommitAsync(1, _heldCommit);
            await _heldCommit.AwaitBlockedPrepareAsync();
            CreateDynamicObserver();
            end(_heldCommit);
         }

         public class and_the_unit_of_work_commits : when_a_dynamic_observer_is_created_while_the_commit_of_a_unit_of_work_that_published_tevent_1_is_under_way
         {
            protected override async Task InitializeAsyncInternal()
            {
               await RegisterObserverDuringCommitAndReleaseAsync(heldCommit => heldCommit.AllowCommit());
               await PublishingUnitOfWork;
               await Engine.AwaitNoTessagesInFlightAsync();
            }

            [PCT] public void the_composed_observer_observes_tevent_1() => ComposedObserverSequenceNumbers.Must().SequenceEqual([1]);
            [PCT] public void the_dynamic_observer_observes_tevent_1_too() => DynamicObserverSequenceNumbers.Must().SequenceEqual([1]);
         }

         public class and_the_unit_of_work_rolls_back_and_one_after_it_commits_tevent_2 : when_a_dynamic_observer_is_created_while_the_commit_of_a_unit_of_work_that_published_tevent_1_is_under_way
         {
            protected override async Task InitializeAsyncInternal()
            {
               await RegisterObserverDuringCommitAndReleaseAsync(heldCommit => heldCommit.ForceRollback());
               await InvokingAsync(async () => await PublishingUnitOfWork).Must().ThrowAsync<TransactionAbortedException>();
               PublishInUnitOfWork(new MyNumberedTevent(2));
               await Engine.AwaitNoTessagesInFlightAsync();
            }

            [PCT] public void the_composed_observer_observes_tevent_2_alone() => ComposedObserverSequenceNumbers.Must().SequenceEqual([2]);
            [PCT] public void the_dynamic_observer_observes_tevent_2_alone_too() => DynamicObserverSequenceNumbers.Must().SequenceEqual([2]);
         }
      }

      public class when_a_dynamic_observer_is_created_while_the_commits_of_units_of_work_that_published_tevents_1_and_2_are_under_way_tevent_2s_ahead : with_an_observer_of_numbered_tevents_composed_with_the_engine
      {
         readonly IThreadGate _firstCommitGate = IThreadGate.NewClosed(WaitTimeout.Seconds(30), "FirstCommitGate");
         readonly CommitBlockingPrepareParticipant _firstBlockedCommit = new();
         readonly CommitBlockingPrepareParticipant _secondBlockedCommit = new();

         protected override async Task InitializeAsyncInternal()
         {
            var first = PublishWithBlockedCommitAsync(1, _firstBlockedCommit, beforeCommit: () => _firstCommitGate.AwaitPassThrough());
            await _firstCommitGate.AwaitQueueLengthEqualToAsync(1);
            var second = PublishWithBlockedCommitAsync(2, _secondBlockedCommit);
            await _secondBlockedCommit.AwaitBlockedPrepareAsync();
            _firstCommitGate.Open();
            await _firstBlockedCommit.AwaitBlockedPrepareAsync();

            CreateDynamicObserver();

            _secondBlockedCommit.AllowCommit();
            await second;
            _firstBlockedCommit.AllowCommit();
            await first;
            await Engine.AwaitNoTessagesInFlightAsync();
         }

         [PCT] public void the_composed_observer_observes_tevent_2_then_tevent_1() => ComposedObserverSequenceNumbers.Must().SequenceEqual([2, 1]);
         [PCT] public void the_dynamic_observer_observes_them_in_that_order_too() => DynamicObserverSequenceNumbers.Must().SequenceEqual([2, 1]);
      }
   }
}
