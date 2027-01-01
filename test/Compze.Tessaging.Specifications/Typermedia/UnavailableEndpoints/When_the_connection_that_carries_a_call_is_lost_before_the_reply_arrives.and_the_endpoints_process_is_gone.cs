using Compze.Must;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Typermedia;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public abstract partial class When_the_connection_that_carries_a_call_is_lost_before_the_reply_arrives
{
   public class and_the_endpoints_process_is_gone : When_the_connection_that_carries_a_call_is_lost_before_the_reply_arrives
   {
      async Task AssertSuccessorRespondsAsync(Func<IRemotableTypermediaNavigator, Task<NumberResource>> call)
      {
         var outcome = await StartWaitingCallAsync(call);
         var successor = await StartServerInstanceAsync();
         await DiscoverSuccessorAsync(successor);

         (await outcome.WaitAsync(WaitTimeout)).Value.Must().Be(1);
         Server.Executed.Must().SequenceEqual([nameof(NumberTuery)]);
         successor.Executed.Must().SequenceEqual([nameof(NumberTuery)]);
      }

      [PCTForEachCaller] public Task the_endpoints_next_process_is_asked_an_asynchronous_tuery_again() => AssertSuccessorRespondsAsync(navigator => navigator.GetAsync(new NumberTuery()));

      [PCTForEachCaller] public Task the_endpoints_next_process_is_asked_a_synchronous_tuery_again() => AssertSuccessorRespondsAsync(navigator => CallSynchronously(() => navigator.Get(new NumberTuery())));

      [PCTForEachCaller] public async Task a_next_process_that_already_listens_at_the_same_address_is_asked_once_discovery_has_identified_it()
      {
         var started = await StartCallAndHoldReplyAsync(navigator => navigator.GetAsync(new NumberTuery()));
         var successor = await StartServerInstanceAsync();
         _relay.Destination = successor.Endpoint.Address!;
         started.LoseConnection();

         await ReconcileUntilCompletedAsync(started.Outcome);
         successor.Executed.Must().SequenceEqual([nameof(NumberTuery)]);
      }

      [PCTForEachCaller] public async Task another_endpoint_that_already_listens_at_the_same_address_is_not_asked_but_the_endpoints_next_process_is()
      {
         var started = await StartCallAndHoldReplyAsync(navigator => navigator.GetAsync(new NumberTuery()));
         var otherServer = new OtherServerDeclaration();
         _relay.Destination = (await StartOtherServerAsync(otherServer)).Address!;
         _relay.Interrupt(DeliveryRelay.Exchange.Advertisement, DeliveryRelay.ExchangePhase.Request); //Never released, so the Caller doesn't identify the other server.
         var previousTimedWaitCount = Clock.StartedTimedWaitCount;
         started.LoseConnection();
         await AwaitCallWaitingForEndpointAsync(started.Outcome, previousTimedWaitCount);
         AssertStillWaiting(started.Outcome);

         var successor = await StartServerInstanceAsync();
         await DiscoverSuccessorAsync(successor);
         await started.Outcome.WaitAsync(WaitTimeout);
         successor.Executed.Must().SequenceEqual([nameof(NumberTuery)]);
         otherServer.Executed.Must().Be(0);
      }

      [PCTForEachCaller] public async Task a_tuery_has_an_unknown_outcome_if_the_next_process_at_the_same_address_speaks_another_version_of_the_transport_protocol()
      {
         SkipWhereAddressShowsProtocolVersion();
         var started = await StartCallAndHoldReplyAsync(navigator => navigator.GetAsync(new NumberTuery()));
         var next = SimulatedNextVersionEndpoint.CreateForMatrixTransport();
         Disposables.Add(next);
         _relay.Destination = next.Address;
         started.LoseConnection();

         (await GetFailureAsync<TessageOutcomeUnknownException>(started.Outcome)).InnerException.Must().BeAssignableTo<TessageNotExecutedException>()
                                                                               .Actual.InnerException.Must().BeAssignableTo<ProtocolVersionMismatchException>();
      }

      async Task AssertOutcomeUnknownOnTimeoutAsync(Func<IRemotableTypermediaNavigator, Task<NumberResource>> call)
      {
         var outcome = await StartWaitingCallAsync(call);
         await AdvanceToEndOfTimeoutAsync(outcome, remaining: HandlerTimeout);

         var failure = await GetFailureAsync<TessageOutcomeUnknownException>(outcome);
         var unavailable = failure.InnerException.Must().BeAssignableTo<HandlerUnavailableException>().Actual;
         unavailable.Message.Must().Contain(ServerDeclaration.Id.ToString()).Contain("known but currently unavailable");
         unavailable.InnerException.Must().BeAssignableTo<IOException>();
         failure.Message.Must().StartWith($"The connection to {_relay.Address.Uri} was lost").Contain(unavailable.Message);
      }

      [PCTForEachCaller] public Task and_no_next_process_starts_an_asynchronous_tuery_fails_when_the_timeout_ends_saying_first_that_the_connection_was_lost_and_then_that_the_endpoint_is_down() =>
         AssertOutcomeUnknownOnTimeoutAsync(navigator => navigator.GetAsync(new NumberTuery()));

      [PCTForEachCaller] public Task and_no_next_process_starts_a_synchronous_tuery_fails_when_the_timeout_ends_saying_first_that_the_connection_was_lost_and_then_that_the_endpoint_is_down() =>
         AssertOutcomeUnknownOnTimeoutAsync(navigator => CallSynchronously(() => navigator.Get(new NumberTuery())));

      [PCTForEachCaller] public async Task a_tuery_waits_no_longer_than_the_timeout_before_and_after_the_connection_was_lost_together_leaving_out_the_time_the_endpoint_had_it()
      {
         await DiscoverAsync();
         var reply = HoldNextReply();
         var outcome = Navigator.GetAsync(new NumberTuery());
         await Clock.AwaitTimedWaitAsync(HandlerTimeout);
         Clock.Advance(TimeSpan.FromSeconds(40));
         AssertStillWaiting(outcome);
         Discovery.Registry.AnnounceEndpointAddress(ServerDeclaration.Id, _relay.Address);
         await ReconcileUntilCompletedAsync(reply.Arrived);
         Clock.Advance(TimeSpan.FromSeconds(100));
         var previousTimedWaitCount = Clock.StartedTimedWaitCount;
         _relay.Block().EndConnections();
         await AwaitCallWaitingForEndpointAsync(outcome, previousTimedWaitCount);

         await AdvanceToEndOfTimeoutAsync(outcome, remaining: TimeSpan.FromSeconds(20));
         await GetFailureAsync<TessageOutcomeUnknownException>(outcome);
      }

      async Task AssertCancellationEndsWaitAsync(Func<IRemotableTypermediaNavigator, CancellationToken, Task<NumberResource>> call)
      {
         using var caller = new CancellationTokenSource();
         var outcome = await StartWaitingCallAsync(navigator => call(navigator, caller.Token));
         await caller.CancelAsync();
         var cancellation = await GetFailureAsync<RemoteCallCanceledException>(outcome);
         cancellation.MayHaveExecuted.Must().BeTrue();
         cancellation.CancellationToken.Must().Be(caller.Token);
      }

      [PCTForEachCaller] public Task cancelling_an_asynchronous_tuery_ends_its_wait_saying_that_it_may_have_been_executed() =>
         AssertCancellationEndsWaitAsync((navigator, cancellationToken) => navigator.GetAsync(new NumberTuery(), cancellationToken));

      [PCTForEachCaller] public Task cancelling_a_synchronous_tuery_ends_its_wait_saying_that_it_may_have_been_executed() =>
         AssertCancellationEndsWaitAsync((navigator, cancellationToken) => CallSynchronously(() => navigator.Get(new NumberTuery(), cancellationToken)));

      async Task AssertDeadlineEndsWaitAsync(Func<IRemotableTypermediaNavigator, RemoteCallDeadline, Task<NumberResource>> call)
      {
         var deadline = RemoteCallDeadline.Seconds(10, Clock);
         var outcome = await StartWaitingCallAsync(navigator => call(navigator, deadline));
         Clock.Advance(TimeSpan.FromSeconds(10));
         (await GetFailureAsync<TessageOutcomeUnknownException>(outcome)).InnerException.Must().BeAssignableTo<TimeoutException>();
      }

      [PCTForEachCaller] public Task the_deadline_of_an_asynchronous_tuery_ends_its_wait_and_its_outcome_is_unknown() =>
         AssertDeadlineEndsWaitAsync((navigator, deadline) => navigator.GetAsync(new NumberTuery(), deadline: deadline));

      [PCTForEachCaller] public Task the_deadline_of_a_synchronous_tuery_ends_its_wait_and_its_outcome_is_unknown() =>
         AssertDeadlineEndsWaitAsync((navigator, deadline) => CallSynchronously(() => navigator.Get(new NumberTuery(), deadline: deadline)));

      async Task AssertStoppingCallerEndsWaitAsync(Func<IRemotableTypermediaNavigator, Task<NumberResource>> call)
      {
         var outcome = await StartWaitingCallAsync(call);
         var stopTask = Caller.StopAsync();
         (await GetFailureAsync<TessageOutcomeUnknownException>(outcome)).InnerException.Must().BeAssignableTo<HandlerUnavailableException>();
         await stopTask.WaitAsync(WaitTimeout);
      }

      [PCTForEachCaller] public Task stopping_the_caller_ends_the_wait_of_an_asynchronous_tuery_and_its_outcome_is_unknown() =>
         AssertStoppingCallerEndsWaitAsync(navigator => navigator.GetAsync(new NumberTuery()));

      [PCTForEachCaller] public Task stopping_the_caller_ends_the_wait_of_a_synchronous_tuery_and_its_outcome_is_unknown() =>
         AssertStoppingCallerEndsWaitAsync(navigator => CallSynchronously(() => navigator.Get(new NumberTuery())));
   }
}
