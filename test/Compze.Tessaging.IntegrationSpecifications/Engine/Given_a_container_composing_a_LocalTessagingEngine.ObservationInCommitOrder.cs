using System.Collections.Concurrent;
using System.Transactions;
using Compze.DependencyInjection;
using Compze.Internals.TransactionsBX.Testing;
using Compze.Must;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tessaging.IntegrationSpecifications.InProcess;
using Compze.Threading;
using Compze.Threading.Tasks;
using Compze.Threading.Testing;
using static Compze.Must.MustActions;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Engine;

public partial class Given_a_container_composing_a_LocalTessagingEngine
{
   public class with_one_observer_per_tevent_and_one_per_unit_of_work : Given_a_container_composing_a_LocalTessagingEngine
   {
      ConcurrentQueue<int> PerTeventObservations { get; } = [];
      ConcurrentQueue<int[]> PerUnitOfWorkObservations { get; } = [];

      protected with_one_observer_per_tevent_and_one_per_unit_of_work() =>
         ComposeContainerWithEngine(engine => engine.ObserveTevents(observe => observe
                                                                       .ForTevent((INumberTevent.Published tevent) => PerTeventObservations.Enqueue(tevent.SequenceNumber))
                                                                       .ForTeventsPerUnitOfWork((IReadOnlyList<INumberTevent.Published> tevents) => PerUnitOfWorkObservations.Enqueue([..tevents.Select(it => it.SequenceNumber)]))));

      public class when_a_unit_of_work_commits_tevent_2_while_the_one_that_committed_tevent_1_before_it_is_held_as_it_completes : with_one_observer_per_tevent_and_one_per_unit_of_work
      {
         readonly IThreadGate _firstCompletionGate = IThreadGate.NewClosed(WaitTimeout.Seconds(30), "FirstCompletionGate");

         protected override async Task InitializeAsyncInternal()
         {
            var firstUnitOfWorkTask = Task.RunOnDedicatedThreadAsync(() => Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork =>
            {
               //Registered before the publish, so that it runs before the handler that the engine registers for the transaction's
               //completion.
               Transaction.Current!.TransactionCompleted += (_, _) => _firstCompletionGate.AwaitPassThrough();
               unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(new NumberedTevent(1));
            }));
            try
            {
               await _firstCompletionGate.AwaitQueueLengthEqualToAsync(1);
               PublishInUnitOfWork(new NumberedTevent(2));
            }
            finally { _firstCompletionGate.Open(); }

            await firstUnitOfWorkTask;
            await Engine.AwaitNoTessagesInFlightAsync();
         }

         [PCT] public void the_observer_of_each_tevent_observes_tevent_1_before_tevent_2() => PerTeventObservations.Must().SequenceEqual([1, 2]);
         [PCT] public void the_per_unit_of_work_observer_observes_tevent_1_before_tevent_2() => PerUnitOfWorkObservations.ToArray().Must().DeepEqual([[1], [2]]);
      }

      public class when_a_unit_of_work_that_published_tevent_1_rolls_back_as_it_prepares_to_commit_and_the_next_commits_tevent_2 : with_one_observer_per_tevent_and_one_per_unit_of_work
      {
         protected override async Task InitializeAsyncInternal()
         {
            Invoking(() => Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork =>
                          {
                             unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(new NumberedTevent(1));
                             //This participant's prepare fails after the engine's participant has prepared, because the publish
                             //enlisted the engine's first.
                             Transaction.Current!.FailOnPrepare();
                          }))
              .Must().Throw<TransactionAbortedException>();
            PublishInUnitOfWork(new NumberedTevent(2));
            await Engine.AwaitNoTessagesInFlightAsync();
         }

         [PCT] public void the_observer_of_each_tevent_observes_tevent_2_alone() => PerTeventObservations.Must().SequenceEqual([2]);
         [PCT] public void the_per_unit_of_work_observer_observes_tevent_2_alone() => PerUnitOfWorkObservations.ToArray().Must().DeepEqual([[2]]);
      }
   }
}
