using Compze.DbPool;
using Compze.DependencyInjection;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tests.Infrastructure.Clock;
using Compze.Tests.Infrastructure.Sql;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.EndpointLifecycle;

public abstract class When_an_endpoint_begins_to_stop_but_its_start_ends_before_the_stop_interrupts_it : EndpointStartSpecification
{
   static readonly TimeSpan SlowTueryThreshold = TimeSpan.FromSeconds(1);

   readonly HeldStartDeclaration _declaration;

   private protected TimerGatingFakeTimeProvider Clock { get; } = new();
   private protected ExactlyOnceEndpoint Endpoint { get; }
   private protected Task StartTask { get; private set; } = Task.CompletedTask;
   private protected Task SecondStartTask { get; private set; } = Task.CompletedTask;
   private protected Task StopTask { get; private set; } = Task.CompletedTask;

   ///<summary>The stop sets this timer before it interrupts the start. So the stop waits here until the start has ended its work.</summary>
   private protected IThreadGate StopGate { get; } = IThreadGate.NewClosed(WaitTimeout.Seconds(30), "the stop, before it interrupts the start");

   protected When_an_endpoint_begins_to_stop_but_its_start_ends_before_the_stop_interrupts_it()
   {
      Clock.GateTimers(SlowTueryThreshold, StopGate);
      _declaration = new HeldStartDeclaration(Clock);
      Endpoint = CreateEndpoint(_declaration, AnnouncerEnvironment);
   }

   ///<summary>Whether <see cref="IEndpoint.StartAsync"/> is called again before the stop begins. The first start prevents the second one<br/>
   /// from beginning its work until the stop has begun.</summary>
   private protected bool IsStartedTwice { get; init; }

   private protected abstract Task<Task> BeginStopAsync();

   ///<summary>Runs when the first start has ended its work, while the stop still waits at <see cref="StopGate"/>.</summary>
   private protected virtual Task ObserveHeldStopAsync() => Task.CompletedTask;

   protected override async Task InitializeAsyncInternal()
   {
      StartTask = Endpoint.StartAsync();
      await _declaration.AwaitStartHeldAsync();
      if(IsStartedTwice) SecondStartTask = Endpoint.StartAsync();
      try
      {
         StopTask = await BeginStopAsync();
         await StopGate.AwaitQueueLengthEqualToAsync(1);
         await _declaration.AwaitStartWorkEndedWithoutInterruptionAsync();
         await ObserveHeldStopAsync();
      }
      finally
      {
         _declaration.ReleaseStart();
         StopGate.Open();
      }

      await GetStartupStatusAsync(StartTask);
      await GetStartupStatusAsync(SecondStartTask);
      await StopTask.WaitAsync(StartupTimeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
   }

   public class because_StopAsync_was_called : When_an_endpoint_begins_to_stop_but_its_start_ends_before_the_stop_interrupts_it
   {
      private protected override Task<Task> BeginStopAsync() => Task.FromResult(Endpoint.StopAsync());

      [PCT] public void the_start_ends_cancelled() => StartTask.Status.Must().Be(TaskStatus.Canceled);

      [PCT] public void the_stop_runs_to_completion() => StopTask.Status.Must().Be(TaskStatus.RanToCompletion);

      public class after_StartAsync_was_called_again : because_StopAsync_was_called
      {
         TaskStatus _secondStartStatusWhileStopHeld;

         public after_StartAsync_was_called_again() => IsStartedTwice = true;

         private protected override async Task ObserveHeldStopAsync() => _secondStartStatusWhileStopHeld = await GetStartupStatusAsync(SecondStartTask);

         [PCT] public void the_second_start_ends_cancelled_without_waiting_for_the_stop() => _secondStartStatusWhileStopHeld.Must().Be(TaskStatus.Canceled);
      }
   }

   public class because_it_is_disposed : When_an_endpoint_begins_to_stop_but_its_start_ends_before_the_stop_interrupts_it
   {
      private protected override Task<Task> BeginStopAsync() => Task.FromResult(Endpoint.DisposeAsync().AsTask());

      [PCT] public void the_start_ends_cancelled() => StartTask.Status.Must().Be(TaskStatus.Canceled);

      [PCT] public void the_disposal_runs_to_completion() => StopTask.Status.Must().Be(TaskStatus.RanToCompletion);

      public class after_StartAsync_was_called_again : because_it_is_disposed
      {
         public after_StartAsync_was_called_again() => IsStartedTwice = true;

         [PCT] public void the_second_start_ends_cancelled() => SecondStartTask.Status.Must().Be(TaskStatus.Canceled);
      }
   }

   public class because_the_session_that_holds_its_process_lock_has_ended : When_an_endpoint_begins_to_stop_but_its_start_ends_before_the_stop_interrupts_it
   {
      static readonly TimeSpan KeepaliveInterval = TimeSpan.FromSeconds(30);

      readonly Task _keepaliveStarted;

      public because_the_session_that_holds_its_process_lock_has_ended() => _keepaliveStarted = Clock.AwaitTimerCreationAsync(KeepaliveInterval);

      private protected override async Task<Task> BeginStopAsync()
      {
         await _keepaliveStarted.WaitAsync(StartupTimeout);
         ServerDatabaseSessions.EndProcessLockSessions(RootContainer.RootResolver.Resolve<IDbPool>().GetDatabase(HeldStartDeclaration.Id.ToString()));
         Clock.Advance(KeepaliveInterval);
         return Endpoint.Stopped;
      }

      [PCT] public void the_start_fails_saying_that_a_fatal_failure_stopped_the_endpoint() => AssertFailedBecauseOfFatalFailure(StartTask);

      [PCT] public void the_inner_exception_of_the_starts_failure_is_what_its_Stopped_task_faults_with() =>
         new { StartupInnerException = StartTask.Exception?.InnerException?.InnerException, StopFailure = StopTask.Exception?.InnerException }
           .Must().Satisfy(it => it.StopFailure != null && it.StartupInnerException == it.StopFailure);

      static void AssertFailedBecauseOfFatalFailure(Task startTask) =>
         (startTask.Exception?.InnerException?.Message).Must().Contain($"The start of endpoint '{HeldStartDeclaration.Name}'")
                                                              .Contain("failed because of an internal fatal failure, which stopped the endpoint");

      public class after_StartAsync_was_called_again : because_the_session_that_holds_its_process_lock_has_ended
      {
         public after_StartAsync_was_called_again() => IsStartedTwice = true;

         [PCT] public void the_second_start_fails_saying_that_a_fatal_failure_stopped_the_endpoint() => AssertFailedBecauseOfFatalFailure(SecondStartTask);
      }
   }

   public class because_another_process_requested_it : When_an_endpoint_begins_to_stop_but_its_start_ends_before_the_stop_interrupts_it
   {
      static readonly TimeSpan HandoverRequestPollInterval = TimeSpan.FromMilliseconds(500);

      readonly HeldStartDeclaration _successorDeclaration = new(TimeProvider.System);
      readonly ExactlyOnceEndpoint _successor;

      public because_another_process_requested_it()
      {
         _successorDeclaration.ReleaseStart();
         _successor = CreateEndpoint(_successorDeclaration, AnnouncerEnvironment);
      }

      private protected override async Task<Task> BeginStopAsync()
      {
         var successorStart = _successor.StartAsync();
         await Clock.AdvanceUntilCompletedAsync(StopGate.AwaitQueueLengthEqualToAsync(1), HandoverRequestPollInterval);
         return successorStart;
      }

      [PCT] public void the_start_fails_saying_that_another_process_requested_the_endpoint() => AssertInterruptedByHandover(StartTask);

      [PCT] public void the_endpoint_of_the_other_process_runs() => _successor.IsRunning.Must().BeTrue();

      static void AssertInterruptedByHandover(Task startTask) =>
         (startTask.Exception?.InnerException?.Message).Must().Contain("was interrupted, because another process requested the endpoint. The endpoint hands over to that process instead of starting");

      public class after_StartAsync_was_called_again : because_another_process_requested_it
      {
         public after_StartAsync_was_called_again() => IsStartedTwice = true;

         [PCT] public void the_second_start_fails_saying_that_another_process_requested_the_endpoint() => AssertInterruptedByHandover(SecondStartTask);
      }
   }
}
