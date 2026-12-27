using System.Collections.Concurrent;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tessaging.IntegrationSpecifications.InProcess;
using Compze.Threading;
using Compze.Threading.Testing;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Engine;

public partial class Given_a_container_composing_a_LocalTessagingEngine
{
   public abstract class with_an_observer_held_while_observing_the_first_of_its_tevents : Given_a_container_composing_a_LocalTessagingEngine
   {
      static readonly TimeSpan CancellationCheckTimeout = TimeSpan.FromSeconds(10);
      readonly IThreadGate _observerGate = IThreadGate.NewClosed(WaitTimeout.Seconds(10), nameof(_observerGate));
      protected ConcurrentQueue<string> ScopedObserverResults { get; } = [];

      protected with_an_observer_held_while_observing_the_first_of_its_tevents() =>
         ComposeContainerWithEngine(components => components.Register(Scoped.For<ObserverScopeComponent>().CreatedBy(() => new ObserverScopeComponent())),
                                    engine => engine.ObserveTevents(observe => observe.ForTevent(async (INumberTevent.Published tevent, IScopeResolver scope) =>
                                    {
                                       await _observerGate.AwaitPassThroughAsync();
                                       ScopedObserverResults.Enqueue(scope.Resolve<ObserverScopeComponent>().Describe(tevent));
                                    })));

      protected async Task PublishFirstTeventAndAwaitBlockedObserverAsync()
      {
         PublishInUnitOfWork(new NumberedTevent(1));
         await _observerGate.AwaitQueueLengthEqualToAsync(1);
      }

      protected static async Task<TaskStatus> CancelWaitAndGetStatusAsync(Func<CancellationToken, Task> wait)
      {
         using var cancellation = new CancellationTokenSource();
         var waitTask = wait(cancellation.Token);
         await cancellation.CancelAsync();
         //The exceptions can be ignored, because the returned status shows whether the wait has ended or is still running.
         try { await waitTask.WaitAsync(CancellationCheckTimeout); }
         catch(Exception exception) when(exception is OperationCanceledException or TimeoutException) {}
         return waitTask.Status;
      }

      protected void ReleaseObserver() => _observerGate.Open();

      sealed class ObserverScopeComponent
      {
         internal string Describe(INumberTevent.Published tevent) => $"observed {tevent.SequenceNumber}";
      }
   }

   public class after_cancelling_a_wait_for_no_tessages_in_flight_while_the_observer_is_held : with_an_observer_held_while_observing_the_first_of_its_tevents
   {
      TaskStatus _cancelledWaitStatus;
      string[] _resultsAfterSecondWait = [];

      protected override async Task InitializeAsyncInternal()
      {
         await PublishFirstTeventAndAwaitBlockedObserverAsync();
         _cancelledWaitStatus = await CancelWaitAndGetStatusAsync(Engine.AwaitNoTessagesInFlightAsync);
         ReleaseObserver();
         await Engine.AwaitNoTessagesInFlightAsync();
         _resultsAfterSecondWait = [..ScopedObserverResults];
      }

      [PCT] public void the_wait_ends_cancelled_while_the_observer_is_still_held() => _cancelledWaitStatus.Must().Be(TaskStatus.Canceled);

      [PCT] public void the_observer_goes_on_with_a_component_of_its_scope_and_a_later_wait_completes_once_it_has() =>
         _resultsAfterSecondWait.Must().SequenceEqual(["observed 1"]);
   }

   public class after_cancelling_a_stop_of_the_engine_while_the_observer_is_held : with_an_observer_held_while_observing_the_first_of_its_tevents
   {
      string _stopTimeoutMessage = "";
      bool _wasEngineStoppedBeforeObserverRelease;
      InvalidOperationException? _publicationRejectionDuringStop;
      string[] _resultsAfterStop = [];
      TimeoutException? _stoppedTaskTimeout;
      TimeoutException? _stopTimeout;

      protected override async Task InitializeAsyncInternal()
      {
         await PublishFirstTeventAndAwaitBlockedObserverAsync();
         using var cancellation = new CancellationTokenSource();
         var stopTask = Engine.StopAsync(cancellation.Token);
         await cancellation.CancelAsync();
         try { await stopTask; }
         catch(TimeoutException timeout)
         {
            _stopTimeout = timeout;
            _stopTimeoutMessage = timeout.Message;
         }
         _wasEngineStoppedBeforeObserverRelease = Engine.Stopped.IsCompleted;

         try { PublishInUnitOfWork(new NumberedTevent(2)); }
         catch(InvalidOperationException rejection) { _publicationRejectionDuringStop = rejection; }

         ReleaseObserver();
         try { await Engine.Stopped; }
         catch(TimeoutException timeout) { _stoppedTaskTimeout = timeout; }
         _resultsAfterStop = [..ScopedObserverResults];
      }

      [PCT] public void the_stop_throws_a_timeout_five_seconds_after_the_cancellation_naming_the_observer_it_still_waits_for() =>
         _stopTimeoutMessage.Must().Contain("after its stop was forced").Contain($"the observer of {typeof(INumberTevent.Published).FullName}");

      [PCT] public void the_engine_has_not_stopped_while_the_observer_is_held() => _wasEngineStoppedBeforeObserverRelease.Must().BeFalse();

      [PCT] public void a_unit_of_work_that_would_begin_publishing_once_the_stop_has_begun_is_rejected() =>
         _publicationRejectionDuringStop.Must().NotBeNull().Actual.Message.Must().Contain("has stopped or is stopping, so it rejects a unit of work");

      [PCT] public void the_engine_has_stopped_once_the_observer_has_observed_the_tevent_committed_before_the_stop() =>
         _resultsAfterStop.Must().SequenceEqual(["observed 1"]);

      [PCT] public void its_Stopped_task_then_faults_with_the_timeout_the_stop_threw() => _stoppedTaskTimeout.Must().Be(_stopTimeout);
   }
}
