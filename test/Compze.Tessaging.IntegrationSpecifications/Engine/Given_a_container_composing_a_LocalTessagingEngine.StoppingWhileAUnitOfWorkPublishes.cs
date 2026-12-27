using System.Collections.Concurrent;
using Compze.DependencyInjection;
using Compze.Must;
using Compze.Tessaging.Engine;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tessaging.IntegrationSpecifications.InProcess;
using Compze.Threading;
using Compze.Threading.Testing;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Engine;

public partial class Given_a_container_composing_a_LocalTessagingEngine
{
   public class when_the_engine_stops_while_a_unit_of_work_that_has_published_a_tevent_has_not_committed : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly IThreadGate _postPublicationGate = IThreadGate.NewClosed(WaitTimeout.Seconds(30), nameof(_postPublicationGate));
      readonly ConcurrentQueue<int> _observedSequenceNumbers = [];
      bool _wasStopCompletedBeforeUnitOfWorkRelease;
      InvalidOperationException? _publicationRejectionDuringStop;
      int[] _observationsAtStopCompletion = [];

      public when_the_engine_stops_while_a_unit_of_work_that_has_published_a_tevent_has_not_committed() =>
         ComposeContainerWithEngine(engine => engine.ObserveTevents(observe => observe.ForTevent((INumberTevent.Published tevent) => _observedSequenceNumbers.Enqueue(tevent.SequenceNumber))));

      protected override async Task InitializeAsyncInternal()
      {
         var publishTask = Task.Run(() => Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork =>
         {
            unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(new NumberedTevent(1));
            _postPublicationGate.AwaitPassThrough();
         }));
         await _postPublicationGate.AwaitQueueLengthEqualToAsync(1);

         var stopTask = Container.RootResolver.Resolve<ILocalTessagingEngine>().StopAsync();
         var observationsAtStopCompletion = stopTask.ContinueWith(_ => _observedSequenceNumbers.ToArray(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
         //Long enough for the stop to complete if it didn't wait for the unit of work.
         _wasStopCompletedBeforeUnitOfWorkRelease = await stopTask.TryAwaitCompletionWithinAsync(TimeSpan.FromMilliseconds(500));
         try { Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork => unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(new NumberedTevent(2))); }
         catch(InvalidOperationException rejection) { _publicationRejectionDuringStop = rejection; }

         _postPublicationGate.Open();
         await publishTask;
         await stopTask;
         _observationsAtStopCompletion = await observationsAtStopCompletion;
      }

      [PCT] public void the_stop_does_not_complete_while_the_unit_of_work_is_held() => _wasStopCompletedBeforeUnitOfWorkRelease.Must().BeFalse();

      [PCT] public void a_unit_of_work_that_would_begin_publishing_during_the_stop_is_rejected_stating_that_the_engine_is_stopping() =>
         _publicationRejectionDuringStop.Must().NotBeNull().Actual.Message.Must().Contain("is stopping");

      [PCT] public void the_tevent_the_held_unit_of_work_published_is_observed_before_the_stop_completes() =>
         _observationsAtStopCompletion.Must().SequenceEqual([1]);
   }

   public class when_the_engine_is_stopped_in_a_unit_of_work_that_has_published_a_tevent : Given_a_container_composing_a_LocalTessagingEngine
   {
      readonly ConcurrentQueue<int> _observedSequenceNumbers = [];
      bool _wasStopFaultedSynchronously;
      string _stopFailureMessage = "";
      int[] _observationsAfterDrain = [];

      public when_the_engine_is_stopped_in_a_unit_of_work_that_has_published_a_tevent()
      {
         ComposeContainerWithEngine(engine => engine.ObserveTevents(observe => observe.ForTevent((INumberTevent.Published tevent) => _observedSequenceNumbers.Enqueue(tevent.SequenceNumber))));
         Container.ScopeFactory.ExecuteUnitOfWork(unitOfWork =>
         {
            unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().Publish(new NumberedTevent(1));
            var stopTask = Container.RootResolver.Resolve<ILocalTessagingEngine>().StopAsync();
            _wasStopFaultedSynchronously = stopTask.IsFaulted;
            _stopFailureMessage = stopTask.Exception?.InnerException?.Message ?? "";
         });
      }

      protected override async Task InitializeAsyncInternal()
      {
         await Container.RootResolver.Resolve<ILocalTessagingEngine>().AwaitNoTessagesInFlightAsync();
         _observationsAfterDrain = [.._observedSequenceNumbers];
      }

      [PCT] public void the_stop_has_failed_when_it_returns() => _wasStopFaultedSynchronously.Must().BeTrue();

      [PCT] public void its_failure_says_that_it_could_never_complete_as_it_would_wait_for_the_unit_of_work_it_runs_in() =>
         _stopFailureMessage.Must().Contain("was called in a unit of work that has published or sent through the engine, so it could never complete");

      [PCT] public void the_engine_goes_on_running_so_the_tevent_the_unit_of_work_committed_is_observed() =>
         _observationsAfterDrain.Must().SequenceEqual([1]);
   }
}
