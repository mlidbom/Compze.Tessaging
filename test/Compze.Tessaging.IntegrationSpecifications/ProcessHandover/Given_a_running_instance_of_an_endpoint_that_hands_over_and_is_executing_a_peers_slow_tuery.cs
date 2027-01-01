using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.IntegrationSpecifications.Hosting;
using Compze.Tessaging.Tests.Infrastructure.Hosting;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.ProcessHandover;

public abstract class Given_a_running_instance_of_an_endpoint_that_hands_over_and_is_executing_a_peers_slow_tuery : UniversalTestBase
{
   static readonly TimeSpan SlowTueryThreshold = TimeSpan.FromSeconds(1);
   static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(30);
   static readonly TimeSpan SuccessorAnnouncementTimeout = TimeSpan.FromMinutes(1);
   static readonly TimeSpan TestTimeout = TimeSpan.FromMinutes(1);

   readonly IDependencyInjectionContainer _root;
   readonly TemporaryEndpointRegistry _registry = new();
   readonly SharedVocab _vocab = new();
   readonly BestEffortEndpoint _peer;
   readonly VocabEndpointInstance _firstInstance;
   readonly VocabEndpointInstance _secondInstance;
   Task<VocabMeaningResource> _tuery = null!;
   Task _secondStart = Task.CompletedTask;
   TimeSpan _firstStopDuration;
   string _returnedMeaning = "";

   protected Given_a_running_instance_of_an_endpoint_that_hands_over_and_is_executing_a_peers_slow_tuery()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      _root = builder.Build();
      _firstInstance = new VocabEndpointInstance(_root, _vocab, WaitTimeout.Seconds(30), registry: _registry.Registry);
      _secondInstance = new VocabEndpointInstance(_root, _vocab, WaitTimeout.Seconds(30), registry: _registry.Registry);
      _peer = new VocabReader().Build(_root.CreateCloneContainerBuilder(), MatrixBestEffortEnvironment.WithDiscovery(_registry.Registry));
   }

   protected override async Task InitializeAsyncInternal()
   {
      await _firstInstance.Endpoint.StartAsync();
      _firstInstance.ChangeMeaning("to eat", onPrepare: () => {});
      await _peer.StartAsync();
      await _peer.AwaitReadinessAsync(ReadinessTypes.From(typeof(VocabMeaningTuery)));
      _firstInstance.MeaningTueryGate.Close();
      _tuery = _peer.ServiceLocator.Resolve<IRemotableTypermediaNavigator>().GetAsync(new VocabMeaningTuery());
      await _firstInstance.MeaningTueryGate.AwaitQueueLengthEqualToAsync(1);
   }

   void StartSecond() => _secondStart = _secondInstance.Endpoint.StartAsync();

   async Task AwaitFirstStopAsync(Func<Task> stopFirst)
   {
      var clock = _firstInstance.Clock;
      var slowTueryTimerCreated = clock.AwaitTimerCreationAsync(SlowTueryThreshold);
      var startTime = clock.GetUtcNow();
      var stopTask = stopFirst();
      await slowTueryTimerCreated.WaitAsync(TestTimeout);
      clock.Advance(SlowTueryThreshold);
      await stopTask.WaitAsync(TestTimeout);
      _firstStopDuration = clock.GetUtcNow() - startTime;
   }

   async Task AwaitResultFromSecondAsync()
   {
      await _secondStart.WaitAsync(TestTimeout);
      _returnedMeaning = (await _tuery.WaitAsync(TestTimeout)).Meaning;
   }

   protected override async Task DisposeAsyncInternal()
   {
      _firstInstance.MeaningTueryGate.Open();
      await _peer.DisposeAsync();
      await _secondInstance.DisposeAsync();
      await _firstInstance.DisposeAsync();
      await _root.DisposeAsync();
      _registry.Dispose();
   }

   public class when_the_second_starts : Given_a_running_instance_of_an_endpoint_that_hands_over_and_is_executing_a_peers_slow_tuery
   {
      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await AwaitFirstStopAsync(() =>
         {
            StartSecond();
            return _firstInstance.Endpoint.Stopped;
         });
         await AwaitResultFromSecondAsync();
      }

      [PCT] public void the_first_stops_before_its_stop_would_be_forced() => _firstStopDuration.Must().BeLessThan(StopTimeout);

      [PCT] public void the_second_executes_the_tuery_and_the_peer_gets_its_result() => (_returnedMeaning, _secondInstance.MeaningTueryGate.Passed).Must().Be(("to eat", 1));
   }

   public class when_the_first_is_told_to_hand_over_and_the_second_starts_while_the_first_is_stopping : Given_a_running_instance_of_an_endpoint_that_hands_over_and_is_executing_a_peers_slow_tuery
   {
      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await AwaitFirstStopAsync(() =>
         {
            var handover = _firstInstance.Endpoint.HandOverToSuccessorAsync(SuccessorAnnouncementTimeout);
            StartSecond();
            return handover;
         });
         await _firstInstance.DisposeAsync();
         await AwaitResultFromSecondAsync();
      }

      [PCT] public void the_first_stops_before_its_stop_would_be_forced() => _firstStopDuration.Must().BeLessThan(StopTimeout);

      [PCT] public void the_second_executes_the_tuery_and_the_peer_gets_its_result() => (_returnedMeaning, _secondInstance.MeaningTueryGate.Passed).Must().Be(("to eat", 1));
   }

   public abstract class when_the_second_starts_and_the_firsts_handover_request_callback_waits_until_the_tuerys_handler_has_ended : Given_a_running_instance_of_an_endpoint_that_hands_over_and_is_executing_a_peers_slow_tuery
   {
      readonly TaskCompletionSource _callbackStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

      protected when_the_second_starts_and_the_firsts_handover_request_callback_waits_until_the_tuerys_handler_has_ended() =>
         _firstInstance.HandoverRequestCallback = cancellationToken =>
         {
            _callbackStarted.SetResult();
            return _firstInstance.MeaningTueryEnded.Task.WaitAsync(cancellationToken);
         };

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         StartSecond();
         await _callbackStarted.Task.WaitAsync(TestTimeout);
      }

      public class and_the_first_is_told_to_hand_over_meanwhile : when_the_second_starts_and_the_firsts_handover_request_callback_waits_until_the_tuerys_handler_has_ended
      {
         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            await AwaitFirstStopAsync(() => _firstInstance.Endpoint.HandOverToSuccessorAsync(SuccessorAnnouncementTimeout));
            await _firstInstance.DisposeAsync();
            await AwaitResultFromSecondAsync();
         }

         [PCT] public void the_first_stops_before_its_stop_would_be_forced() => _firstStopDuration.Must().BeLessThan(StopTimeout);

         [PCT] public void the_second_executes_the_tuery_and_the_peer_gets_its_result() => (_returnedMeaning, _secondInstance.MeaningTueryGate.Passed).Must().Be(("to eat", 1));
      }

      public class and_the_first_is_stopped_meanwhile : when_the_second_starts_and_the_firsts_handover_request_callback_waits_until_the_tuerys_handler_has_ended
      {
         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            await AwaitFirstStopAsync(() => _firstInstance.Endpoint.StopAsync());
            await _firstInstance.DisposeAsync();
            await AwaitResultFromSecondAsync();
         }

         [PCT] public void the_first_stops_before_its_stop_would_be_forced_since_the_second_has_requested_the_endpoint() => _firstStopDuration.Must().BeLessThan(StopTimeout);

         [PCT] public void the_second_executes_the_tuery_and_the_peer_gets_its_result() => (_returnedMeaning, _secondInstance.MeaningTueryGate.Passed).Must().Be(("to eat", 1));
      }
   }
}
