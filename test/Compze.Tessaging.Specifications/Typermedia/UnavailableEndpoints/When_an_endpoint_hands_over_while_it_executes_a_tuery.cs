using Compze.DependencyInjection;
using Compze.Internals.Logging;
using Compze.Must;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure.XUnit;
using Xunit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public abstract class When_an_endpoint_hands_over_while_it_executes_a_tuery : SlowTuerySpecification
{
   const string HandlerFailureMessage = "7D0B6E52 the handler wrapped the cancellation";

   public class that_ends_less_than_a_second_after_the_stop_began : When_an_endpoint_hands_over_while_it_executes_a_tuery
   {
      [PCTForEachCaller] public async Task the_caller_gets_its_result()
      {
         var tuery = await StartTueryAsync();
         var handover = await StartHandoverAsync();
         StopClock.Advance(SlowTueryThreshold - TimeSpan.FromMilliseconds(1));
         Server.ReleaseGreeting();

         (await tuery.WaitAsync(WaitTimeout)).Message.Must().Be("Greta");
         await handover.WaitAsync(WaitTimeout);
      }
   }

   public class that_is_still_running_a_second_after_the_stop_began : When_an_endpoint_hands_over_while_it_executes_a_tuery
   {
      async Task<Task> StartHandoverThatCancelsTueryAsync()
      {
         var handover = await StartHandoverAsync();
         StopClock.Advance(SlowTueryThreshold);
         await Server.Greeting.Cancelled;
         return handover;
      }

      async Task AssertSuccessorExecutesAsync(Task<Greeting> tuery, Func<Task<Task>> startHandover)
      {
         var previousTimedWaitCount = Clock.StartedTimedWaitCount;
         var handover = await startHandover();
         await AwaitCallWaitingForEndpointAsync(tuery, previousTimedWaitCount);
         AssertStillWaiting(tuery);
         await handover.WaitAsync(WaitTimeout);

         var successor = await StartServerInstanceAsync();
         successor.ReleaseGreeting();
         await DiscoverSuccessorAsync(successor);
         (await tuery.WaitAsync(WaitTimeout)).Message.Must().Be("Greta");
         successor.GreetingExecutions.Must().Be(1);
         Server.GreetingExecutions.Must().Be(1);
      }

      [PCTForEachCaller] public async Task the_stop_ends_and_the_successor_executes_an_asynchronous_tuery() =>
         await AssertSuccessorExecutesAsync(await StartTueryAsync(), StartHandoverThatCancelsTueryAsync);

      [PCTForEachCaller] public async Task the_stop_ends_and_the_successor_executes_a_synchronous_tuery() =>
         await AssertSuccessorExecutesAsync(await StartTueryAsync(GetGreetingSynchronouslyAsync), StartHandoverThatCancelsTueryAsync);

      [PCTForEachCaller] public async Task the_stop_ends_and_the_successor_executes_a_tuery_whose_handler_wraps_the_cancellation_in_another_exception() =>
         await AssertSuccessorExecutesAsync(await StartTueryAsync(createCancellationException: it => new InvalidOperationException(HandlerFailureMessage, new OperationCanceledException(it))),
                                            StartHandoverThatCancelsTueryAsync);

      [PCTForEachCaller] public async Task the_caller_gets_the_result_if_the_handler_finishes_despite_the_cancellation()
      {
         var tuery = await StartTueryThatIgnoresCancellationAsync();
         var handover = await StartHandoverThatCancelsTueryAsync();
         Server.ReleaseGreeting();

         (await tuery.WaitAsync(WaitTimeout)).Message.Must().Be("Greta");
         await handover.WaitAsync(WaitTimeout);
      }

      [PCTForEachCaller] public async Task the_caller_gets_a_handler_failure_if_the_handler_finishes_despite_the_cancellation_with_a_result_that_cannot_be_serialized()
      {
         var execution = Server.HoldOtherCall();
         execution.CreateCancellationException = null;
         var tuery = Navigator.GetAsync(new UnreliableTuery());
         await execution.Started;
         var handover = await StartHandoverAsync();
         StopClock.Advance(SlowTueryThreshold);
         await execution.Cancelled;
         execution.Release();

         await GetFailureAsync<TessageHandlerFailedException>(tuery);
         await handover.WaitAsync(WaitTimeout);
      }

      [PCTForEachCaller] public async Task the_tuery_fails_when_the_handler_availability_timeout_ends_if_no_successor_starts()
      {
         var tuery = await StartTueryAsync();
         var previousTimedWaitCount = Clock.StartedTimedWaitCount;
         await StartHandoverThatCancelsTueryAsync();
         await AwaitCallWaitingForEndpointAsync(tuery, previousTimedWaitCount);
         await AdvanceToEndOfTimeoutAsync(tuery, remaining: HandlerTimeout);

         (await GetFailureAsync<HandlerUnavailableException>(tuery)).InnerException.Must().BeAssignableTo<EndpointStoppingBeforeExecutionException>();
      }

      [PCTForEachCaller] public async Task the_stop_waits_for_a_handler_that_ignores_the_cancellation_and_is_forced_after_30_seconds()
      {
         var tuery = await StartTueryThatIgnoresCancellationAsync();
         var previousTimedWaitCount = Clock.StartedTimedWaitCount;
         var handover = await StartHandoverThatCancelsTueryAsync();
         StopClock.Advance(StopTimeout - SlowTueryThreshold - TimeSpan.FromMilliseconds(1));
         AssertStillWaiting(tuery);
         handover.IsCompleted.Must().BeFalse();
         Clock.StartedTimedWaitCount.Must().Be(previousTimedWaitCount);

         StopClock.Advance(TimeSpan.FromMilliseconds(1));
         await AwaitCallWaitingForEndpointAsync(tuery, previousTimedWaitCount); //The forced stop closes the connection, so the caller sends the tuery once more.
         AssertStillWaiting(tuery);
         handover.IsCompleted.Must().BeFalse();

         Server.ReleaseGreeting();
         await handover.WaitAsync(WaitTimeout);
      }

      async Task AssertServerExecutesAsync(string tessageType, Func<Task> call)
      {
         var execution = Server.HoldOtherCall();
         var outcome = call();
         await execution.Started;
         await StartTueryAsync();
         var handover = await StartHandoverThatCancelsTueryAsync();
         execution.Release();

         await outcome.WaitAsync(WaitTimeout);
         await handover.WaitAsync(WaitTimeout);
         Server.Executed.Must().SequenceEqual([tessageType]);
         execution.IsCancelled.Must().BeFalse();
      }

      [PCTForEachCaller] public Task a_tommand_with_a_result_that_runs_at_the_same_time_finishes() =>
         AssertServerExecutesAsync(nameof(RecordNumberTommand), () => Navigator.PostAsync(RecordNumberTommand.Create(1)));

      [PCTForEachCaller] public Task a_tommand_without_a_result_that_runs_at_the_same_time_finishes() =>
         AssertServerExecutesAsync(nameof(RecordNumberVoidTommand), () => Navigator.PostAsync(RecordNumberVoidTommand.Create(1)));

      [PCTForEachCaller] public Task a_nontransactional_tommand_that_runs_at_the_same_time_finishes() =>
         AssertServerExecutesAsync(nameof(ExternalActionTommand), () => Navigator.PostAsync(new ExternalActionTommand()));

      [PCTForEachCaller] public Task a_tuery_that_the_endpoint_sent_to_itself_and_that_runs_at_the_same_time_finishes() =>
         AssertServerExecutesAsync(nameof(LoopbackTuery), () => Server.Endpoint.ServiceLocator.Resolve<IRemotableTypermediaNavigator>().GetAsync(new LoopbackTuery()));

      [Collection(nameof(LogRecordingSpecifications))]
      public class and_the_log_is_recorded : that_is_still_running_a_second_after_the_stop_began
      {
         [PCT] public async Task one_line_at_the_level_information_has_the_exception_that_the_handler_throws_and_contains_the_tuerys_type_and_for_how_long_it_was_executed()
         {
            using var log = new RecordedLog();
            await StartTueryAsync(createCancellationException: _ => new InvalidOperationException(HandlerFailureMessage));
            var handover = await StartHandoverThatCancelsTueryAsync();
            await handover.WaitAsync(WaitTimeout);

            var line = log.GetLinesAboveDebugLevel(HandlerFailureMessage).Single();
            line.Level.Must().Be(LogLevel.Info);
            line.Exception.Must().BeAssignableTo<InvalidOperationException>().Actual.Message.Must().Be(HandlerFailureMessage);
            line.RenderedMessage().Must().Contain($"TypermediaTuery {typeof(GreetingTuery).FullName}, for 1 s");
         }
      }
   }
}
