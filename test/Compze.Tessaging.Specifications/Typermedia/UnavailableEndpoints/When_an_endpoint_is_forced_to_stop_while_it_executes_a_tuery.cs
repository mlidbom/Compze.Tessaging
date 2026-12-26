using Compze.Must;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure.XUnit;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public class When_an_endpoint_is_forced_to_stop_while_it_executes_a_tuery : ReplacedServerSpecification
{
   protected override TimeProvider ServerClock { get; } = new FakeTimeProvider(); //This clock never advances, so the Server's stop never times out while it waits for the handler.

   async Task AssertSuccessorRespondsAsync(Func<IRemotableTypermediaNavigator, Task<Greeting>> call)
   {
      var outcome = call(Navigator);
      await Server.GreetingStarted;
      var previousTimedWaitCount = Clock.StartedTimedWaitCount;
      var stopTask = Server.Endpoint.StopAsync(new CancellationToken(canceled: true));
      await AwaitCallWaitingForEndpointAsync(outcome, previousTimedWaitCount);
      AssertStillWaiting(outcome);
      stopTask.IsCompleted.Must().BeFalse();

      var successor = await StartServerInstanceAsync();
      successor.ReleaseGreeting();
      await DiscoverSuccessorAsync(successor);

      (await outcome.WaitAsync(WaitTimeout)).Message.Must().Be("asked again");
      successor.GreetingExecutions.Must().Be(1);
      Server.GreetingExecutions.Must().Be(1);

      Server.ReleaseGreeting();
      await stopTask.WaitAsync(WaitTimeout);
   }

   [PCTForEachCaller] public Task an_asynchronous_tuery_waits_for_the_endpoints_next_process_which_answers_it() =>
      AssertSuccessorRespondsAsync(navigator => navigator.GetAsync(new GreetingTuery { Name = "asked again" }));

   [PCTForEachCaller] public Task a_synchronous_tuery_waits_for_the_endpoints_next_process_which_answers_it() =>
      AssertSuccessorRespondsAsync(navigator => CallSynchronously(() => navigator.Get(new GreetingTuery { Name = "asked again" })));
}
