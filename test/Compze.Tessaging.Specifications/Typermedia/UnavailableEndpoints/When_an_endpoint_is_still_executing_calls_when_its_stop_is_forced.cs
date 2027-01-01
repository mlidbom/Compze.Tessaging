using Compze.DependencyInjection;
using Compze.Internals.Logging;
using Compze.Must;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure.XUnit;
using Xunit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public class When_an_endpoint_is_still_executing_calls_when_its_stop_is_forced : SlowTuerySpecification
{
   static readonly TimeSpan FinalJoinTimeout = TimeSpan.FromSeconds(5);

   async Task<string> GetStopTimeoutMessageAsync()
   {
      var stopTask = Server.Endpoint.StopAsync(new CancellationToken(canceled: true));
      await StopClock.AwaitTimedWaitAsync(FinalJoinTimeout);
      StopClock.Advance(FinalJoinTimeout);
      return (await GetFailureAsync<TimeoutException>(stopTask)).Message;
   }

   async Task ReleaseCallsAsync(HeldExecution otherCall)
   {
      Server.ReleaseGreeting();
      otherCall.Release();
      await Server.Endpoint.Stopped.WaitAsync(WaitTimeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
   }

   HeldExecution HoldOtherCallThatIgnoresCancellation()
   {
      var execution = Server.HoldOtherCall();
      execution.CreateCancellationException = null;
      return execution;
   }

   [PCTForEachCaller] public async Task the_TimeoutException_names_the_type_of_each_call_of_another_endpoint_or_client_and_says_for_how_long_it_has_been_executed()
   {
      await StartTueryThatIgnoresCancellationAsync();
      StopClock.Advance(TimeSpan.FromSeconds(10));
      var tommandExecution = HoldOtherCallThatIgnoresCancellation();
      _ = Navigator.PostAsync(RecordNumberTommand.Create(1));
      await tommandExecution.Started;
      StopClock.Advance(TimeSpan.FromSeconds(2.5));

      (await GetStopTimeoutMessageAsync()).Must().Contain($"Requests of other endpoints and clients that it is still executing: TypermediaTuery {typeof(GreetingTuery).FullName}, for 17.5 s; "
                                                        + $"TypermediaTommandWithResult {typeof(RecordNumberTommand).FullName}, for 7.5 s.");
      await ReleaseCallsAsync(tommandExecution);
   }

   [PCT] public async Task the_TimeoutException_names_the_type_of_a_call_that_the_endpoint_sent_to_itself_and_says_for_how_long_it_has_been_executed()
   {
      var tueryExecution = HoldOtherCallThatIgnoresCancellation();
      _ = Server.Endpoint.ServiceLocator.Resolve<IRemotableTypermediaNavigator>().GetAsync(new LoopbackTuery());
      await tueryExecution.Started;

      (await GetStopTimeoutMessageAsync()).Must().Contain($"Requests that it sent to itself that it is still executing: TypermediaTuery {typeof(LoopbackTuery).FullName}, for 5 s.");
      await ReleaseCallsAsync(tueryExecution);
   }

   [Collection(nameof(LogRecordingSpecifications))]
   public class and_the_handler_of_a_tuery_then_throws : When_an_endpoint_is_still_executing_calls_when_its_stop_is_forced
   {
      const string HandlerFailureMessage = "0F4B77C9 the handler threw after the stop had been forced";

      [PCT] public async Task the_warning_contains_the_tuerys_type()
      {
         using var log = new RecordedLog();
         await StartTueryAsync(createCancellationException: _ => new InvalidOperationException(HandlerFailureMessage));
         await Server.Endpoint.StopAsync(new CancellationToken(canceled: true)).WaitAsync(WaitTimeout);

         var line = log.GetLinesAboveDebugLevel(HandlerFailureMessage).Single();
         line.Level.Must().Be(LogLevel.Warning);
         line.RenderedMessage().Must().Contain($"TypermediaTuery {typeof(GreetingTuery).FullName}");
      }
   }
}
