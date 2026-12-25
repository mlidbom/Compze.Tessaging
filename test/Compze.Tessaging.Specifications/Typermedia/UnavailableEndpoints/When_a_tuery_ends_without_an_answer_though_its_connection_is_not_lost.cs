using Compze.Must;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure.XUnit;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public class When_a_tuery_ends_without_an_answer_though_its_connection_is_not_lost : ReplacedServerSpecification
{
   readonly FakeTimeProvider _serverClock = new();
   protected override TimeProvider ServerClock => _serverClock;

   async Task AssertFailsWithoutBeingAskedAgainAsync(Func<IRemotableTypermediaNavigator, Task<NumberResource>> call)
   {
      Server.FailHandlersWith(new InvalidOperationException("The handler fails."));
      (await GetFailureAsync<TessageHandlerFailedException>(call(Navigator))).Message.Must().Contain("The handler fails.");
      Server.Executed.Must().SequenceEqual([nameof(NumberTuery)]);
   }

   [PCTForEachCaller] public Task because_its_handler_fails_an_asynchronous_tuery_is_not_asked_again() => AssertFailsWithoutBeingAskedAgainAsync(navigator => navigator.GetAsync(new NumberTuery()));

   [PCTForEachCaller] public Task because_its_handler_fails_a_synchronous_tuery_is_not_asked_again() => AssertFailsWithoutBeingAskedAgainAsync(navigator => CallSynchronously(() => navigator.Get(new NumberTuery())));

   async Task AssertExpiresWithoutBeingAskedAgainAsync(Func<IRemotableTypermediaNavigator, RemoteCallDeadline, Task<Greeting>> call)
   {
      var outcome = call(Navigator, RemoteCallDeadline.Seconds(10, Clock));
      await Server.GreetingBegun;
      Clock.Advance(TimeSpan.FromSeconds(10));
      (await GetFailureAsync<TessageOutcomeUnknownException>(outcome)).InnerException.Must().BeAssignableTo<TimeoutException>();
      Server.GreetingExecutions.Must().Be(1);
   }

   [PCTForEachCaller] public Task because_its_deadline_expires_while_its_handler_runs_an_asynchronous_tuery_is_not_asked_again() =>
      AssertExpiresWithoutBeingAskedAgainAsync((navigator, deadline) => navigator.GetAsync(new GreetingTuery(), deadline: deadline));

   [PCTForEachCaller] public Task because_its_deadline_expires_while_its_handler_runs_a_synchronous_tuery_is_not_asked_again() =>
      AssertExpiresWithoutBeingAskedAgainAsync((navigator, deadline) => CallSynchronously(() => navigator.Get(new GreetingTuery(), deadline: deadline)));

   [PCTForEachCaller] public async Task because_the_endpoint_reports_that_its_outcome_is_unknown_it_is_not_asked_again()
   {
      var outcome = Navigator.GetAsync(new GreetingTuery(), deadline: RemoteCallDeadline.Seconds(10, Clock));
      await Server.GreetingBegun;
      _serverClock.Advance(TimeSpan.FromSeconds(10));
      Server.ReleaseGreeting();
      (await GetFailureAsync<TessageOutcomeUnknownException>(outcome)).Message.Must().Contain("Outcome: OutcomeUnknown");
      Server.GreetingExecutions.Must().Be(1);
   }

   [PCTForEachCaller] public async Task because_its_caller_cancels_it_while_its_handler_runs_it_is_not_asked_again()
   {
      using var caller = new CancellationTokenSource();
      var outcome = Navigator.GetAsync(new GreetingTuery(), caller.Token);
      await Server.GreetingBegun;
      await caller.CancelAsync();
      (await GetFailureAsync<RemoteCallCanceledException>(outcome)).MayHaveExecuted.Must().BeTrue();
      Server.GreetingExecutions.Must().Be(1);
   }

   async Task AssertDisposingTheCallerEndsTheTueryAsync(Func<IRemotableTypermediaNavigator, Task<Greeting>> call)
   {
      var outcome = call(Navigator);
      await Server.GreetingBegun;
      var disposing = Caller.DisposeAsync().AsTask();
      await GetFailureAsync<TessageOutcomeUnknownException>(outcome);
      await disposing.WaitAsync(WaitTimeout);
      Server.GreetingExecutions.Must().Be(1);
   }

   [PCTForEachCaller] public Task because_the_caller_is_disposed_an_asynchronous_tuery_is_not_asked_again() =>
      AssertDisposingTheCallerEndsTheTueryAsync(navigator => navigator.GetAsync(new GreetingTuery()));

   [PCTForEachCaller] public Task because_the_caller_is_disposed_a_synchronous_tuery_is_not_asked_again() =>
      AssertDisposingTheCallerEndsTheTueryAsync(navigator => CallSynchronously(() => navigator.Get(new GreetingTuery())));
}
