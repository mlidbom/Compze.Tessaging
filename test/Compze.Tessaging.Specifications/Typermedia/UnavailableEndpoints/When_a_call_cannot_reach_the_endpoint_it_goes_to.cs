using Compze.Must;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.FramedConnections;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.Typermedia.Client;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public abstract class When_a_call_cannot_reach_the_endpoint_it_goes_to : ReplacedServerSpecification
{
   private protected override async Task<Task<TResult>> StartWaitingCallAsync<TResult>(Func<IRemotableTypermediaNavigator, Task<TResult>> call)
   {
      var outcome = await StartCallAfterConnectionLossDetectedAsync(call, AwaitCallWaitingForEndpointAsync);
      AssertStillWaiting(outcome);
      return outcome;
   }

   async Task<Task<TResult>> StartCallAfterConnectionLossDetectedAsync<TResult>(Func<IRemotableTypermediaNavigator, Task<TResult>> call, Func<Task, int, Task> awaitProgress)
   {
      while(true)
      {
         var previousTimedWaitCount = Clock.StartedTimedWaitCount;
         var outcome = call(Navigator);
         await awaitProgress(outcome, previousTimedWaitCount);
         if(outcome.Exception?.InnerException is not TessageOutcomeUnknownException) return outcome;
      }
   }

   static async Task AwaitEndAsync(Task call, int previousTimedWaitCount) => await call.WaitAsync(WaitTimeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

   async Task AssertSuccessorExecutesOnceAsync(Func<IRemotableTypermediaNavigator, Task<NumberResource>> call)
   {
      var outcome = await StartWaitingCallAsync(call);
      var successor = await StartServerInstanceAsync();
      await DiscoverSuccessorAsync(successor);

      await outcome.WaitAsync(WaitTimeout);
      successor.Executed.Must().SequenceEqual([nameof(NumberTuery)]);
      Server.Executed.Must().BeEmpty();
   }

   public class because_the_endpoint_has_stopped : When_a_call_cannot_reach_the_endpoint_it_goes_to
   {
      EndpointAddress _serverAddress = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _serverAddress = Server.Endpoint.Address!;
         await Server.Endpoint.StopAsync();
      }

      [PCTForEachCaller] public async Task a_call_of_a_type_that_no_discovered_endpoint_handles_then_fails_with_the_reason_for_the_endpoints_address()
      {
         await StartWaitingCallAsync(navigator => navigator.PostAsync(RecordNumberTommand.Create(1)));
         var previousTimedWaitCount = Clock.StartedTimedWaitCount;
         var unhandled = Navigator.GetAsync(new UnhandledTuery());
         await AwaitCallWaitingForEndpointAsync(unhandled, previousTimedWaitCount);
         Clock.Advance(HandlerTimeout);
         var failure = await GetFailureAsync<NoHandlerForTypermediaTypeException>(unhandled);
         failure.FailedConnections.Keys.Must().SequenceEqual([_serverAddress]);
         failure.FailedConnections[_serverAddress].Must().BeAssignableTo<IOException>();
      }

      [PCTForEachCaller] public Task the_endpoints_next_process_executes_an_asynchronous_call_once() => AssertSuccessorExecutesOnceAsync(navigator => navigator.GetAsync(new NumberTuery()));

      [PCTForEachCaller] public Task the_endpoints_next_process_executes_a_synchronous_call_once() => AssertSuccessorExecutesOnceAsync(navigator => CallSynchronously(() => navigator.Get(new NumberTuery())));

      async Task AssertFailsOnTimeoutAsync(Func<IRemotableTypermediaNavigator, Task<NumberResource>> call)
      {
         var outcome = await StartWaitingCallAsync(call);
         await AdvanceToEndOfTimeoutAsync(outcome, remaining: HandlerTimeout);
         var failure = await GetFailureAsync<HandlerUnavailableException>(outcome);
         failure.Message.Must().Contain(ServerDeclaration.Id.ToString()).Contain("known but currently unavailable").Contain("handler-availability timeout");
         failure.InnerException.Must().BeAssignableTo<IOException>();
      }

      [PCTForEachCaller] public Task and_no_next_process_starts_an_asynchronous_call_fails_when_the_timeout_ends_saying_that_the_endpoint_is_down() =>
         AssertFailsOnTimeoutAsync(navigator => navigator.PostAsync(RecordNumberTommand.Create(1)));

      [PCTForEachCaller] public Task and_no_next_process_starts_a_synchronous_call_fails_when_the_timeout_ends_saying_that_the_endpoint_is_down() =>
         AssertFailsOnTimeoutAsync(navigator => CallSynchronously(() => navigator.Post(RecordNumberTommand.Create(1))));

      [PCTForEachCaller] public async Task stopping_the_caller_ends_the_calls_wait_saying_that_the_call_was_not_executed()
      {
         var outcome = await StartWaitingCallAsync(navigator => navigator.PostAsync(RecordNumberTommand.Create(1)));
         var stopTask = Caller.StopAsync();
         (await GetFailureAsync<HandlerUnavailableException>(outcome)).InnerException.Must().BeAssignableTo<IOException>();
         await stopTask.WaitAsync(WaitTimeout);
      }
   }

   public class at_an_address_that_leads_to_a_process_again_later : When_a_call_cannot_reach_the_endpoint_it_goes_to
   {
      private protected DeliveryRelay Relay { get; private set; } = null!;

      protected override async Task<EndpointAddress> GetDiscoveredAddressAsync(BestEffortEndpoint server)
      {
         Relay = await StartRelayAsync(server);
         return Relay.Address;
      }

      async Task AssertSameProcessExecutesOnceAsync(Func<IRemotableTypermediaNavigator, Task<NumberResource>> call)
      {
         Relay.Block().EndConnections();
         var outcome = await StartWaitingCallAsync(call);
         Relay.Unblock();

         await ReconcileUntilCompletedAsync(outcome);
         Server.Executed.Must().SequenceEqual([nameof(NumberTuery)]);
      }

      [PCTForEachCaller] public Task the_same_process_executes_an_asynchronous_call_once_it_can_be_reached_again() =>
         AssertSameProcessExecutesOnceAsync(navigator => navigator.GetAsync(new NumberTuery()));

      [PCTForEachCaller] public Task the_same_process_executes_a_synchronous_call_once_it_can_be_reached_again() =>
         AssertSameProcessExecutesOnceAsync(navigator => CallSynchronously(() => navigator.Get(new NumberTuery())));

      [PCTForEachCaller] public async Task the_endpoints_next_process_executes_the_call_once()
      {
         Relay.Block().EndConnections();
         var outcome = await StartWaitingCallAsync(navigator => navigator.GetAsync(new NumberTuery()));
         var successor = await StartServerInstanceAsync();
         Relay.Destination = successor.Endpoint.Address!;
         Relay.Unblock();

         await ReconcileUntilCompletedAsync(outcome);
         successor.Executed.Must().SequenceEqual([nameof(NumberTuery)]);
         Server.Executed.Must().BeEmpty();
      }

      [PCTForEachCaller] public async Task the_time_the_call_spends_failing_to_connect_counts_against_the_timeout()
      {
         var blockade = Relay.Block();
         var outcome = await StartCallAfterConnectionLossDetectedAsync(navigator => navigator.PostAsync(RecordNumberTommand.Create(1)), (it, _) => Task.WhenAny(it, blockade.ConnectionHeld));
         Clock.Advance(TimeSpan.FromSeconds(40));
         var previousTimedWaitCount = Clock.StartedTimedWaitCount;
         blockade.EndConnections();
         await AwaitCallWaitingForEndpointAsync(outcome, previousTimedWaitCount);

         await AdvanceToEndOfTimeoutAsync(outcome, remaining: TimeSpan.FromSeconds(20));
         await GetFailureAsync<HandlerUnavailableException>(outcome);
      }
   }

   public class and_the_endpoints_next_process_at_the_same_address_speaks_another_version_of_the_transport_protocol : at_an_address_that_leads_to_a_process_again_later
   {
      readonly SimulatedNextVersionEndpoint _next = SimulatedNextVersionEndpoint.CreateForMatrixTransport();

      public and_the_endpoints_next_process_at_the_same_address_speaks_another_version_of_the_transport_protocol() => Disposables.Add(_next);

      static void SkipOverNamedPipes() =>
         Xunit.Assert.SkipWhen(FramedConnectionWire.UsesNamedPipes, "The name of a pipe says which version its server speaks, so a process that speaks another version never listens at the same address.");

      [PCTForEachCaller] public async Task a_call_that_reaches_it_fails_at_once_saying_which_version_it_speaks()
      {
         SkipOverNamedPipes();
         Relay.Block().EndConnections();
         Relay.Destination = _next.Address;
         Relay.Unblock();

         var outcome = await StartCallAfterConnectionLossDetectedAsync(navigator => navigator.PostAsync(RecordNumberTommand.Create(1)),
                                                                         AwaitEndAsync);
         var mismatch = (await GetFailureAsync<TessageNotExecutedException>(outcome)).InnerException.Must().BeAssignableTo<ProtocolVersionMismatchException>().Actual;
         mismatch.EndpointProtocolVersion.Must().Be((int)SimulatedNextVersionEndpoint.ProtocolVersion);
      }

      [PCTForEachCaller] public async Task a_call_that_waits_for_the_next_process_fails_when_the_timeout_ends_naming_its_address_and_the_version_it_speaks()
      {
         SkipOverNamedPipes();
         Relay.Block().EndConnections();
         var outcome = await StartWaitingCallAsync(navigator => navigator.PostAsync(RecordNumberTommand.Create(1)));
         Relay.Destination = _next.Address;
         Relay.Unblock();
         //When the Caller has queried the address for the second time, it has recorded the first response.
         await ReconcileUntilAsync(() => _next.ConnectionCount >= 2);

         await AdvanceToEndOfTimeoutAsync(outcome, remaining: HandlerTimeout);
         var failure = await GetFailureAsync<HandlerUnavailableException>(outcome);
         failure.Message.Must().Contain($"{Relay.Address.Uri}: The endpoint speaks version {SimulatedNextVersionEndpoint.ProtocolVersion} of Compze's transport protocol");
         failure.InnerException.Must().BeAssignableTo<ProtocolVersionMismatchException>().Actual.EndpointProtocolVersion.Must().Be((int)SimulatedNextVersionEndpoint.ProtocolVersion);
      }
   }
}
