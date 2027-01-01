using Compze.Threading.Tasks;
using System.Data.Common;
using System.Diagnostics;
using Compze.Abstractions;
using Compze.DbPool;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Internals.Testing.Utilities.Awaiting;
using Compze.Must;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Endpoints.Exceptions;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Clock;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.Sql;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;
using static Compze.Must.MustActions;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.ProcessHandover;

public abstract partial class Given_a_running_instance_of_an_exactly_once_endpoint : UniversalTestBase
{
   readonly IDependencyInjectionContainer _root;
   readonly List<VocabEndpointInstance> _instances = [];

   private protected SharedVocab Vocab { get; } = new();

   private protected VocabEndpointInstance FirstInstance { get; }

   protected Given_a_running_instance_of_an_exactly_once_endpoint(WaitTimeout? firstHandoverTimeout)
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      _root = builder.Build();
      FirstInstance = CreateInstance(firstHandoverTimeout);
   }

   private protected VocabEndpointInstance CreateInstance(WaitTimeout? handoverTimeout)
   {
      var instance = new VocabEndpointInstance(_root, Vocab, handoverTimeout);
      _instances.Add(instance);
      return instance;
   }

   private protected IReservedDatabase DomainDatabase => _root.RootResolver.Resolve<IDbPool>().GetDatabase(VocabEndpoint.Id.ToString());

   protected override async Task InitializeAsyncInternal() => await FirstInstance.Endpoint.StartAsync();

   private protected static bool IsProcessLockHolderRegistration(DbCommand command) =>
      command.Parameters.Contains("LockName") && Equals(command.Parameters["LockName"].Value, $"Compze.Tessaging.Endpoint:{nameof(VocabEndpoint)}");

   protected override async Task DisposeAsyncInternal()
   {
      foreach(var instance in Enumerable.Reverse(_instances)) await instance.DisposeAsync();
      await _root.DisposeAsync();
   }

   public partial class that_hands_over_between_processes() : Given_a_running_instance_of_an_exactly_once_endpoint(WaitTimeout.Seconds(30))
   {
      public class when_another_instance_that_hands_over_starts : that_hands_over_between_processes
      {
         readonly VocabEndpointInstance _secondInstance;

         public when_another_instance_that_hands_over_starts() => _secondInstance = CreateInstance(WaitTimeout.Seconds(30));

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            await _secondInstance.Endpoint.StartAsync();
         }

         [PCT] public void the_second_runs() => _secondInstance.Endpoint.IsRunning.Must().BeTrue();

         [PCT] public void the_first_has_stopped() => FirstInstance.Endpoint.Stopped.IsCompletedSuccessfully.Must().BeTrue();

         [PCT] public void the_first_has_run_its_handover_request_callback_once() => FirstInstance.HandoverRequestCount.Must().Be(1);

         [PCT] public async Task disposing_the_first_throws_nothing() => await FirstInstance.DisposeAsync();
      }

      public class when_tommands_the_first_sent_itself_wait_behind_one_it_fails_to_handle_and_another_instance_that_hands_over_and_sends_itself_one_more_when_claimed_starts : that_hands_over_between_processes
      {
         static readonly IReadOnlyList<int> FirstAppendNumbers = [1, 2, 3, 4, 5];
         static readonly IReadOnlyList<int> SecondClaimAppendNumbers = [6];
         readonly VocabEndpointInstance _secondInstance;

         public when_tommands_the_first_sent_itself_wait_behind_one_it_fails_to_handle_and_another_instance_that_hands_over_and_sends_itself_one_more_when_claimed_starts()
         {
            FirstInstance.FailAllAppendAttempts = true;
            _secondInstance = CreateInstance(WaitTimeout.Seconds(30));
            _secondInstance.ClaimAppendNumbers = SecondClaimAppendNumbers;
         }

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            await FirstInstance.SendAppendTommandsToSelfAsync(FirstAppendNumbers);
            await FirstInstance.AppendAttemptGate.AwaitAsync(it => it.Passed >= 2);
            await _secondInstance.Endpoint.StartAsync();
            await _secondInstance.AppendAttemptGate.AwaitPassedThroughCountEqualToAsync(FirstAppendNumbers.Count + SecondClaimAppendNumbers.Count);
            await Task.Delay(TimeSpan.FromMilliseconds(500)); //Long enough to detect a tommand that is handled twice.
         }

         [PCT] public void the_second_appends_each_number_once_the_firsts_in_the_order_it_sent_them_then_its_own() => Vocab.Meaning.Must().Be("123456");

         [PCT] public void the_second_attempts_to_append_once_for_each_number() => _secondInstance.AppendAttemptGate.Passed.Must().Be(FirstAppendNumbers.Count + SecondClaimAppendNumbers.Count);
      }

      public class when_another_instance_that_hands_over_starts_while_a_component_of_the_firsts_container_is_slow_to_dispose : that_hands_over_between_processes
      {
         readonly VocabEndpointInstance _secondInstance;
         TaskStatus _secondStartupStatusDuringDisposal;

         public when_another_instance_that_hands_over_starts_while_a_component_of_the_firsts_container_is_slow_to_dispose() => _secondInstance = CreateInstance(WaitTimeout.Seconds(30));

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            FirstInstance.ContainerDisposalGate.Close();
            Task startTask = Task.CompletedTask;
            try
            {
               startTask = _secondInstance.Endpoint.StartAsync();
               await FirstInstance.ContainerDisposalGate.AwaitQueueLengthEqualToAsync(1);
               await Task.Delay(TimeSpan.FromMilliseconds(500));
               _secondStartupStatusDuringDisposal = startTask.Status;
            }
            finally
            {
               FirstInstance.ContainerDisposalGate.Open();
               await startTask;
            }
         }

         [PCT] public void the_second_has_not_claimed_the_endpoint_while_the_firsts_container_is_being_disposed() =>
            _secondStartupStatusDuringDisposal.Must().Be(TaskStatus.WaitingForActivation);

         [PCT] public void the_second_runs_once_the_firsts_container_is_disposed() => _secondInstance.Endpoint.IsRunning.Must().BeTrue();
      }

      public class when_another_instance_that_hands_over_starts_while_a_component_of_the_firsts_container_takes_longer_to_dispose_than_the_stop_is_given_to_drain : that_hands_over_between_processes
      {
         readonly VocabEndpointInstance _secondInstance;

         public when_another_instance_that_hands_over_starts_while_a_component_of_the_firsts_container_takes_longer_to_dispose_than_the_stop_is_given_to_drain() => _secondInstance = CreateInstance(WaitTimeout.Seconds(60));

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            FirstInstance.ContainerDisposalGate.Close();
            Task startTask = Task.CompletedTask;
            try
            {
               startTask = _secondInstance.Endpoint.StartAsync();
               await FirstInstance.ContainerDisposalGate.AwaitQueueLengthEqualToAsync(1);
               FirstInstance.Clock.Advance(TimeSpan.FromSeconds(36));
               await Task.Delay(TimeSpan.FromMilliseconds(500)); //Long enough to detect a failure, if advancing the clock ended a timer that causes one.
            }
            finally
            {
               FirstInstance.ContainerDisposalGate.Open();
               await startTask;
            }
         }

         [PCT] public async Task the_firsts_stop_completes_without_failure() => await FirstInstance.Endpoint.Stopped.WaitAsync(TimeSpan.FromSeconds(10));

         [PCT] public void the_second_runs() => _secondInstance.Endpoint.IsRunning.Must().BeTrue();
      }

      public class when_the_first_is_stopped_with_a_cancelled_token_while_a_component_of_its_container_is_slow_to_dispose_as_it_hands_itself_over : that_hands_over_between_processes
      {
         static readonly TimeSpan FinalJoinTimeout = TimeSpan.FromSeconds(5);
         readonly VocabEndpointInstance _secondInstance;
         TimeoutException _stopException = null!;
         TaskStatus _secondStartupStatusAtStopFailure;

         public when_the_first_is_stopped_with_a_cancelled_token_while_a_component_of_its_container_is_slow_to_dispose_as_it_hands_itself_over() => _secondInstance = CreateInstance(WaitTimeout.Seconds(30));

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            FirstInstance.ContainerDisposalGate.Close();
            Task startTask = Task.CompletedTask;
            try
            {
               startTask = _secondInstance.Endpoint.StartAsync();
               await FirstInstance.ContainerDisposalGate.AwaitQueueLengthEqualToAsync(1);
               var finalJoinStarted = FirstInstance.Clock.AwaitTimerCreationAsync(FinalJoinTimeout);
               var stopTask = InvokingAsync(() => FirstInstance.Endpoint.StopAsync(new CancellationToken(canceled: true)).WaitAsync(TimeSpan.FromSeconds(20))).Must().ThrowAsync<TimeoutException>();
               await finalJoinStarted.WaitAsync(TimeSpan.FromSeconds(20));
               FirstInstance.Clock.Advance(FinalJoinTimeout);
               _stopException = (await stopTask).Which;
               _secondStartupStatusAtStopFailure = startTask.Status;
            }
            finally
            {
               FirstInstance.ContainerDisposalGate.Open();
               await startTask;
               //Waits until the handover has ended. Disposing the endpoint before that would throw the exception with which the
               //stop's attempt failed.
               await FirstInstance.Endpoint.Stopped.AwaitCompletionWithinAsync(TimeSpan.FromSeconds(30));
            }
         }

         [PCT] public void the_stop_throws_a_TimeoutException_saying_the_first_had_not_handed_itself_over_when_the_stops_final_join_ended() =>
            _stopException.Message.Must().Contain("had not handed itself over when its final join ended");

         [PCT] public void the_TimeoutException_says_the_first_is_still_disposing_its_container() =>
            _stopException.Message.Must().Contain("it is still disposing its container, to hand the endpoint over");

         [PCT] public void the_second_has_not_claimed_the_endpoint_when_the_stop_throws() => _secondStartupStatusAtStopFailure.Must().Be(TaskStatus.WaitingForActivation);

         [PCT] public void the_second_runs_once_the_firsts_container_is_disposed() => _secondInstance.Endpoint.IsRunning.Must().BeTrue();
      }

      public class when_the_session_holding_the_firsts_process_lock_ends_while_a_component_of_its_container_is_slow_to_dispose_as_it_hands_itself_over : that_hands_over_between_processes
      {
         static readonly TimeSpan KeepaliveInterval = TimeSpan.FromSeconds(30);
         static readonly TimeSpan FinalJoinTimeout = TimeSpan.FromSeconds(5);

         readonly VocabEndpointInstance _secondInstance;
         TaskStatus _firstStopStatusDuringDisposal;
         string? _firstStopFailure;

         public when_the_session_holding_the_firsts_process_lock_ends_while_a_component_of_its_container_is_slow_to_dispose_as_it_hands_itself_over() => _secondInstance = CreateInstance(WaitTimeout.Seconds(60));

         protected override async Task InitializeAsyncInternal()
         {
            var firstProcessLockSession = await DatabaseCommandConnectionCapture.CaptureAsync(() => base.InitializeAsyncInternal(), IsProcessLockHolderRegistration);
            FirstInstance.ContainerDisposalGate.Close();
            try
            {
               using var secondStartupCancellation = new CancellationTokenSource();
               var startTask = _secondInstance.Endpoint.StartAsync(secondStartupCancellation.Token);
               await FirstInstance.ContainerDisposalGate.AwaitQueueLengthEqualToAsync(1);
               await secondStartupCancellation.CancelAsync();
               await InvokingAsync(() => startTask).Must().ThrowAsync<OperationCanceledException>();

               var finalJoinStarted = FirstInstance.Clock.AwaitTimerCreationAsync(FinalJoinTimeout);
               ServerDatabaseSessions.EndSession(DomainDatabase, firstProcessLockSession);
               FirstInstance.Clock.Advance(KeepaliveInterval);
               await finalJoinStarted.WaitAsync(TimeSpan.FromSeconds(30));
               FirstInstance.Clock.Advance(FinalJoinTimeout);
               await FirstInstance.Endpoint.Stopped.TryAwaitCompletionWithinAsync(TimeSpan.FromSeconds(30));
               _firstStopStatusDuringDisposal = FirstInstance.Endpoint.Stopped.Status;
               _firstStopFailure = FirstInstance.Endpoint.Stopped.Exception?.InnerException?.Message;
            }
            finally
            {
               FirstInstance.ContainerDisposalGate.Open();
            }

            await DisposeFirstAfterHandoverAsync();
         }

         async Task DisposeFirstAfterHandoverAsync()
         {
            var stopwatch = Stopwatch.StartNew();
            while(true)
            {
               try
               {
                  await FirstInstance.DisposeAsync();
                  return;
               }
               catch(TimeoutException) when(stopwatch.Elapsed < TimeSpan.FromSeconds(30))
               {
                  await Task.Delay(TimeSpan.FromMilliseconds(100));
               }
            }
         }

         [PCT] public void the_firsts_Stopped_faults_while_its_container_is_still_being_disposed() =>
            _firstStopStatusDuringDisposal.Must().Be(TaskStatus.Faulted);

         [PCT] public void the_fault_says_the_loss_of_the_firsts_process_lock_has_been_reported() =>
            _firstStopFailure.Must().Contain("Loss of the endpoint's process lock has been reported");

         [PCT] public void the_fault_says_the_first_is_still_disposing_its_container() =>
            _firstStopFailure.Must().Contain("Work is still running (disposing its container, to hand the endpoint over)");
      }

      public class when_a_third_instance_that_hands_over_requests_the_endpoint_while_another_is_held_in_its_work_when_claimed : that_hands_over_between_processes
      {
         readonly VocabEndpointInstance _secondInstance;
         readonly VocabEndpointInstance _thirdInstance;
         Exception _secondStartupException = null!;

         public when_a_third_instance_that_hands_over_requests_the_endpoint_while_another_is_held_in_its_work_when_claimed()
         {
            _secondInstance = CreateInstance(WaitTimeout.Seconds(30));
            _thirdInstance = CreateInstance(WaitTimeout.Seconds(30));
         }

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            await FirstInstance.DisposeAsync();
            _secondInstance.ClaimCallbackGate.Close();
            var secondStartup = InvokingAsync(() => _secondInstance.Endpoint.StartAsync()).Must().ThrowAsync<Exception>();
            await _secondInstance.ClaimCallbackGate.AwaitQueueLengthEqualToAsync(1);
            await _thirdInstance.Endpoint.StartAsync();
            _secondStartupException = (await secondStartup).Which;
         }

         [PCT] public void the_seconds_start_fails_saying_another_process_requested_the_endpoint_during_it_so_it_hands_itself_over_instead_of_starting() =>
            _secondStartupException.Message.Must().Contain("was interrupted, because another process requested the endpoint. The endpoint hands over to that process instead of starting");

         [PCT] public void the_seconds_start_fails_with_no_OperationCanceledException() =>
            _secondStartupException.GetType().Must().Satisfy(it => !it.IsAssignableTo(typeof(OperationCanceledException)));

         [PCT] public void the_second_never_runs_its_handover_request_callback() => _secondInstance.HandoverRequestCount.Must().Be(0);

         [PCT] public void the_third_runs() => _thirdInstance.Endpoint.IsRunning.Must().BeTrue();
      }

      public class when_the_first_is_stopped_as_another_instance_that_hands_over_starts_and_is_then_disposed_while_a_component_of_its_container_is_slow_to_dispose : that_hands_over_between_processes
      {
         readonly VocabEndpointInstance _secondInstance;
         TaskStatus _secondStartupStatusAfterFirstStop;
         TaskStatus _secondStartupStatusDuringDisposal;

         public when_the_first_is_stopped_as_another_instance_that_hands_over_starts_and_is_then_disposed_while_a_component_of_its_container_is_slow_to_dispose() => _secondInstance = CreateInstance(WaitTimeout.Seconds(30));

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            FirstInstance.ContainerDisposalGate.Close();
            Task startTask = Task.CompletedTask;
            Task disposalTask = Task.CompletedTask;
            try
            {
               var stopTask = FirstInstance.Endpoint.StopAsync();
               startTask = _secondInstance.Endpoint.StartAsync();
               await stopTask;
               await Task.Delay(TimeSpan.FromMilliseconds(500));
               _secondStartupStatusAfterFirstStop = startTask.Status;
               //Runs in a separate task. Once the endpoint has stopped, its disposal starts to dispose the container on the
               //calling thread, and the held component then blocks that thread.
               disposalTask = Task.Run(async () => await FirstInstance.DisposeAsync());
               await FirstInstance.ContainerDisposalGate.AwaitQueueLengthEqualToAsync(1);
               await Task.Delay(TimeSpan.FromMilliseconds(500));
               _secondStartupStatusDuringDisposal = startTask.Status;
            }
            finally
            {
               FirstInstance.ContainerDisposalGate.Open();
               await disposalTask;
               await startTask;
            }
         }

         [PCT] public void the_second_has_not_claimed_the_endpoint_once_the_firsts_stop_has_ended() => _secondStartupStatusAfterFirstStop.Must().Be(TaskStatus.WaitingForActivation);

         [PCT] public void the_second_has_not_claimed_the_endpoint_while_the_firsts_container_is_being_disposed() =>
            _secondStartupStatusDuringDisposal.Must().Be(TaskStatus.WaitingForActivation);

         [PCT] public void the_second_runs_once_the_first_is_disposed() => _secondInstance.Endpoint.IsRunning.Must().BeTrue();
      }

      public class when_another_instance_that_hands_over_starts_while_a_unit_of_work_of_the_first_changing_the_vocab_commits : that_hands_over_between_processes
      {
         readonly VocabEndpointInstance _secondInstance;
         bool _wasSecondInstanceStartedBeforeCommitResumed;

         public when_another_instance_that_hands_over_starts_while_a_unit_of_work_of_the_first_changing_the_vocab_commits() => _secondInstance = CreateInstance(WaitTimeout.Seconds(30));

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            var commitGate = IThreadGate.NewClosed(WaitTimeout.Seconds(30));
            var unitOfWorkTask = Task.RunOnDedicatedThreadAsync(() => FirstInstance.ChangeMeaning("to eat", onPrepare: () => commitGate.AwaitPassThrough()));
            Task startTask = Task.CompletedTask;
            try
            {
               await commitGate.AwaitQueueLengthEqualToAsync(1);
               startTask = _secondInstance.Endpoint.StartAsync();
               await FirstInstance.Endpoint.PollAwaitAsync(it => !it.IsRunning, timeout: WaitTimeout.Seconds(10));
               _wasSecondInstanceStartedBeforeCommitResumed = startTask.IsCompleted;
            }
            finally
            {
               commitGate.Open();
               await unitOfWorkTask;
               await startTask;
            }
         }

         [PCT] public void the_second_has_not_started_while_the_firsts_unit_of_work_commits() => _wasSecondInstanceStartedBeforeCommitResumed.Must().BeFalse();

         [PCT] public void the_second_reads_the_meaning_the_unit_of_work_committed_when_claimed() => _secondInstance.MeaningAtClaim.Must().Be("to eat");
      }
   }

   public class that_does_not_hand_over_between_processes() : Given_a_running_instance_of_an_exactly_once_endpoint(firstHandoverTimeout: null)
   {
      public class when_another_instance_that_hands_over_waiting_a_second_starts : that_does_not_hand_over_between_processes
      {
         readonly VocabEndpointInstance _secondInstance;
         EndpointAlreadyRunningInAnotherProcessException _rejection = null!;

         public when_another_instance_that_hands_over_waiting_a_second_starts() => _secondInstance = CreateInstance(WaitTimeout.Seconds(1));

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            _rejection = (await InvokingAsync(() => _secondInstance.Endpoint.StartAsync()).Must().ThrowAsync<EndpointAlreadyRunningInAnotherProcessException>()).Which;
         }

         [PCT] public void the_seconds_start_fails_saying_the_process_running_the_endpoint_did_not_respond_to_its_handover_request() =>
            _rejection.Message.Must().Contain("is still running in another process, which did not hand over the endpoint within").Contain("of this process's request");

         [PCT] public void the_rejection_names_the_process_running_the_endpoint() =>
            _rejection.Message.Must().Contain($"held for running the endpoint {nameof(VocabEndpoint)}, by process {Environment.ProcessId}");

         [PCT] public void the_rejection_names_the_domain_database_holding_the_endpoints_process_lock_and_its_server_as_a_connection_to_it_names_them() =>
            _rejection.Message.Must().Contain($"its process lock in the domain database {DomainDatabase.GetDatabaseDescription()} is still held for running the endpoint");

         [PCT] public void the_rejection_says_only_a_process_declaring_handover_responds() =>
            _rejection.Message.Must().Contain($"responds to a request only if it declares {nameof(ExactlyOnceEndpointBuilder)}.{nameof(ExactlyOnceEndpointBuilder.EnableProcessHandover)}");

         [PCT] public void the_first_runs_on() => FirstInstance.Endpoint.IsRunning.Must().BeTrue();

         public class and_the_first_is_then_disposed_and_a_third_instance_that_hands_over_starts : when_another_instance_that_hands_over_waiting_a_second_starts
         {
            readonly VocabEndpointInstance _thirdInstance;

            public and_the_first_is_then_disposed_and_a_third_instance_that_hands_over_starts() => _thirdInstance = CreateInstance(WaitTimeout.Seconds(30));

            protected override async Task InitializeAsyncInternal()
            {
               await base.InitializeAsyncInternal();
               await FirstInstance.DisposeAsync();
               await _thirdInstance.Endpoint.StartAsync();
               await Task.Delay(TimeSpan.FromSeconds(1.5));
            }

            [PCT] public void the_third_runs_on_since_the_second_withdrew_its_request_after_timing_out() => _thirdInstance.Endpoint.IsRunning.Must().BeTrue();
         }
      }

      public class when_the_first_is_stopped_and_another_instance_starts : that_does_not_hand_over_between_processes
      {
         readonly VocabEndpointInstance _secondInstance;
         EndpointAlreadyRunningInAnotherProcessException _secondStartupRejection = null!;

         public when_the_first_is_stopped_and_another_instance_starts() => _secondInstance = CreateInstance(handoverTimeout: null);

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            await FirstInstance.Endpoint.StopAsync();
            _secondStartupRejection = (await InvokingAsync(() => _secondInstance.Endpoint.StartAsync()).Must().ThrowAsync<EndpointAlreadyRunningInAnotherProcessException>()).Which;
         }

         [PCT] public void the_seconds_start_is_rejected_naming_the_first_as_the_process_running_the_endpoint() =>
            _secondStartupRejection.Message.Must().Contain($"held for running the endpoint {nameof(VocabEndpoint)}, by process {Environment.ProcessId}");

         [PCT] public void the_seconds_rejection_names_the_domain_database_holding_the_endpoints_process_lock_and_its_server_as_a_connection_to_it_names_them() =>
            _secondStartupRejection.Message.Must().Contain($"its process lock in the domain database {DomainDatabase.GetDatabaseDescription()} is held for running the endpoint");

         public class and_the_first_is_then_disposed_and_a_third_instance_starts : when_the_first_is_stopped_and_another_instance_starts
         {
            readonly VocabEndpointInstance _thirdInstance;

            public and_the_first_is_then_disposed_and_a_third_instance_starts() => _thirdInstance = CreateInstance(handoverTimeout: null);

            protected override async Task InitializeAsyncInternal()
            {
               await base.InitializeAsyncInternal();
               await FirstInstance.DisposeAsync();
               await _thirdInstance.Endpoint.StartAsync();
            }

            [PCT] public void the_third_runs() => _thirdInstance.Endpoint.IsRunning.Must().BeTrue();
         }
      }

      public class when_another_instance_that_hands_over_requests_handover_and_a_third_that_hands_over_waiting_two_seconds_starts_while_that_request_is_active : that_does_not_hand_over_between_processes
      {
         static readonly TimeSpan SecondHandoverTimeout = TimeSpan.FromMinutes(1);
         static readonly TimeSpan ThirdHandoverTimeout = TimeSpan.FromSeconds(2);

         static readonly TimeSpan KeepaliveInterval = TimeSpan.FromSeconds(30);

         readonly VocabEndpointInstance _secondInstance;
         readonly VocabEndpointInstance _thirdInstance;
         EndpointAlreadyRunningInAnotherProcessException _thirdStartupRejection = null!;

         public when_another_instance_that_hands_over_requests_handover_and_a_third_that_hands_over_waiting_two_seconds_starts_while_that_request_is_active()
         {
            _secondInstance = CreateInstance(new WaitTimeout(SecondHandoverTimeout));
            _thirdInstance = CreateInstance(new WaitTimeout(ThirdHandoverTimeout));
         }

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            var secondRequestStarted = _secondInstance.Clock.AwaitTimerCreationAsync(KeepaliveInterval);
            var secondStartup = InvokingAsync(() => _secondInstance.Endpoint.StartAsync()).Must().ThrowAsync<EndpointAlreadyRunningInAnotherProcessException>();
            await secondRequestStarted.WaitAsync(TimeSpan.FromSeconds(30));
            var thirdStartup = InvokingAsync(() => _thirdInstance.Endpoint.StartAsync()).Must().ThrowAsync<EndpointAlreadyRunningInAnotherProcessException>();
            await _thirdInstance.Clock.AdvanceUntilCompletedAsync(thirdStartup, ThirdHandoverTimeout);
            _thirdStartupRejection = (await thirdStartup).Which;
            _secondInstance.Clock.Advance(SecondHandoverTimeout);
            await secondStartup;
         }

         [PCT] public void the_thirds_start_fails_saying_it_never_requested_handover_because_another_process_requested_it_for_the_entire_two_seconds() =>
            _thirdStartupRejection.Message.Must().Contain("This process could not request the endpoint within its timeout of 2 seconds: only one process can request it at a time, and the request of another process was in progress the whole time");

         [PCT] public void the_thirds_rejection_names_the_process_running_the_endpoint() =>
            _thirdStartupRejection.Message.Must().Contain($"held for running the endpoint {nameof(VocabEndpoint)}, by process {Environment.ProcessId}");

         [PCT] public void the_thirds_rejection_names_the_domain_database_holding_the_endpoints_process_lock_and_its_server_as_a_connection_to_it_names_them() =>
            _thirdStartupRejection.Message.Must().Contain($"The endpoint's process lock in the domain database {DomainDatabase.GetDatabaseDescription()} is held for running the endpoint");
      }
   }
}
