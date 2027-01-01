using Compze.DependencyInjection;
using Compze.Internals.Logging;
using Compze.Internals.Logging.Testing;
using Compze.Must;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public class When_an_endpoint_is_still_executing_calls_when_its_stop_is_forced : SlowTuerySpecification
{
   static readonly TimeSpan FinalJoinTimeout = TimeSpan.FromSeconds(5);

   async Task<string> GetStopTimeoutMessageAsync(ServerInstance server)
   {
      var stopTask = server.Endpoint.StopAsync(new CancellationToken(canceled: true));
      await StopClock.AwaitTimedWaitAsync(FinalJoinTimeout);
      StopClock.Advance(FinalJoinTimeout);
      return (await GetFailureAsync<TimeoutException>(stopTask)).Message;
   }

   static async Task ReleaseCallsAsync(ServerInstance server, HeldExecution otherCall)
   {
      server.ReleaseGreeting();
      otherCall.Release();
      await server.Endpoint.Stopped.WaitAsync(WaitTimeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
   }

   static HeldExecution HoldOtherCallThatIgnoresCancellation(ServerInstance server)
   {
      var execution = server.HoldOtherCall();
      execution.CreateCancellationException = null;
      return execution;
   }

   [PCTForEachCaller] public async Task the_TimeoutException_names_the_type_of_each_call_of_another_endpoint_or_client_and_says_for_how_long_it_has_been_executed()
   {
      await StartTueryThatIgnoresCancellationAsync();
      StopClock.Advance(TimeSpan.FromSeconds(10));
      var tommandExecution = HoldOtherCallThatIgnoresCancellation(Server);
      _ = Navigator.PostAsync(RecordNumberTommand.Create(1));
      await tommandExecution.Started;
      StopClock.Advance(TimeSpan.FromSeconds(2.5));

      (await GetStopTimeoutMessageAsync(Server)).Must().Contain($"Requests of other endpoints and clients that it is still executing: TypermediaTuery {typeof(GreetingTuery).FullName}, for 17.5 s; "
                                                        + $"TypermediaTommandWithResult {typeof(RecordNumberTommand).FullName}, for 7.5 s.");
      await ReleaseCallsAsync(Server, tommandExecution);
   }

   [PCT] public async Task the_TimeoutException_names_the_type_of_a_call_that_the_endpoint_sent_to_itself_and_says_for_how_long_it_has_been_executed()
   {
      //No other endpoint or client has discovered this instance, so none is connected to it. Its stop would also wait for connected ones to close their connections, and that
      //wait is as long as the final join, on the same clock. The fact could then advance the clock for that wait, before the final join had begun.
      var server = await StartServerInstanceAsync(StopClock);
      var tueryExecution = HoldOtherCallThatIgnoresCancellation(server);
      _ = server.Endpoint.ServiceLocator.Resolve<IRemotableTypermediaNavigator>().GetAsync(new LoopbackTuery());
      await tueryExecution.Started;

      (await GetStopTimeoutMessageAsync(server)).Must().Contain($"Requests that it sent to itself that it is still executing: TypermediaTuery {typeof(LoopbackTuery).FullName}, for 5 s.");
      await ReleaseCallsAsync(server, tueryExecution);
   }

   public class and_the_handler_of_a_tuery_then_throws : When_an_endpoint_is_still_executing_calls_when_its_stop_is_forced
   {
      [PCT] public async Task the_warning_contains_the_tuerys_type()
      {
         var handlerFailure = new InvalidOperationException("The handler threw after the stop had been forced");
         using var log = ILogRecorder.Start(LogLevel.Info);
         await StartTueryAsync(createCancellationException: _ => handlerFailure);
         await Server.Endpoint.StopAsync(new CancellationToken(canceled: true)).WaitAsync(WaitTimeout);

         var line = log.Lines.Single(it => it.Exception == handlerFailure);
         line.Level.Must().Be(LogLevel.Warning);
         line.RenderedMessage.Must().Contain($"TypermediaTuery {typeof(GreetingTuery).FullName}");
      }
   }
}
