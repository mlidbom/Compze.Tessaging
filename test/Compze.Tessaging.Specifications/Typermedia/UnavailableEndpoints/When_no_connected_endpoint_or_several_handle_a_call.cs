using Compze.Must;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.Typermedia.Client;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

///<summary>The Caller calls when it is connected to no endpoint that handles the call, or to two, so that no one endpoint is there to send it to.</summary>
public abstract class When_no_connected_endpoint_or_several_handle_a_call : CallerSpecification
{
   async Task<Task<NumberResource>> StartWaitingCallAsync(Func<IRemotableTypermediaNavigator, Task<NumberResource>> call)
   {
      var waitsBefore = Clock.TimedWaitsBegun;
      var outcome = call(Navigator);
      await AwaitWaitingForEndpointAsync(outcome, waitsBefore);
      AssertStillWaiting(outcome);
      return outcome;
   }

   public class because_none_has_been_discovered : When_no_connected_endpoint_or_several_handle_a_call
   {
      async Task AssertExecutedOnceDiscoveredAsync(Func<IRemotableTypermediaNavigator, Task<NumberResource>> call)
      {
         var outcome = await StartWaitingCallAsync(call);
         var server = await StartServerInstanceAsync();
         await DiscoverAsync(new ControlledEndpointDiscovery.Peer(server.Endpoint, typeof(NumberTuery)));
         (await outcome.WaitAsync(WaitTimeout)).Value.Must().Be(1);
         server.Executed.Must().SequenceEqual([nameof(NumberTuery)]);
      }

      [PCTForEachCaller] public Task an_asynchronous_call_waits_until_one_is_discovered_which_executes_it() => AssertExecutedOnceDiscoveredAsync(navigator => navigator.GetAsync(new NumberTuery()));
      [PCTForEachCaller] public Task a_synchronous_call_waits_until_one_is_discovered_which_executes_it() => AssertExecutedOnceDiscoveredAsync(navigator => CallSynchronously(() => navigator.Get(new NumberTuery())));

      async Task AssertFailsWhenTheTimeoutEndsAsync(Func<IRemotableTypermediaNavigator, Task<NumberResource>> call)
      {
         var outcome = await StartWaitingCallAsync(call);
         await AdvanceToEndOfTimeoutAsync(outcome, remaining: HandlerTimeout);
         var failure = await GetFailureAsync<NoHandlerForTypermediaTypeException>(outcome);
         failure.Message.Must().Contain(typeof(NumberTuery).FullName!).Contain("No endpoint discovered so far serves the type").Contain("handler-availability timeout");
         failure.FailedConnections.Count.Must().Be(0);
         failure.InnerException.Must().BeNull();
      }

      [PCTForEachCaller] public Task an_asynchronous_call_fails_when_the_timeout_ends_saying_that_no_endpoint_ever_served_its_type() => AssertFailsWhenTheTimeoutEndsAsync(navigator => navigator.GetAsync(new NumberTuery()));
      [PCTForEachCaller] public Task a_synchronous_call_fails_when_the_timeout_ends_saying_that_no_endpoint_ever_served_its_type() => AssertFailsWhenTheTimeoutEndsAsync(navigator => CallSynchronously(() => navigator.Get(new NumberTuery())));

      [PCTForEachCaller] public async Task stopping_the_caller_ends_the_calls_wait_at_once()
      {
         var outcome = await StartWaitingCallAsync(navigator => navigator.GetAsync(new NumberTuery()));
         var stopping = Caller.StopAsync();
         (await GetFailureAsync<NoHandlerForTypermediaTypeException>(outcome)).Message.Must().Contain("did not wait any longer");
         await stopping.WaitAsync(WaitTimeout);
      }

      [PCTForEachCaller] public async Task a_call_made_once_the_caller_has_stopped_fails_at_once()
      {
         await Caller.StopAsync();
         (await GetFailureAsync<InvalidOperationException>(Navigator.GetAsync(new NumberTuery()))).Message.Must().Contain("sends no tuery or typermedia tommand");
      }
   }

   public class because_two_are_connected : When_no_connected_endpoint_or_several_handle_a_call
   {
      readonly OtherServerDeclaration _otherServer = new();
      ServerInstance _server = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _server = await StartServerInstanceAsync();
         var otherServer = await StartOtherServerAsync(_otherServer);
         await DiscoverAsync(new ControlledEndpointDiscovery.Peer(_server.Endpoint, typeof(RecordNumberTommand)),
                             new ControlledEndpointDiscovery.Peer(otherServer, typeof(SecondEndpointOnlyTuery)));
      }

      [PCTForEachCaller] public async Task the_call_waits_until_one_of_them_goes_and_the_other_executes_it()
      {
         var outcome = await StartWaitingCallAsync(navigator => navigator.GetAsync(new NumberTuery()));
         await DiscoverAsync(new ControlledEndpointDiscovery.Peer(_server.Endpoint, typeof(RecordNumberTommand)));
         (await outcome.WaitAsync(WaitTimeout)).Value.Must().Be(1);
         _otherServer.Executed.Must().Be(0);
      }

      [PCTForEachCaller] public async Task the_call_fails_when_the_timeout_ends_naming_both()
      {
         var outcome = await StartWaitingCallAsync(navigator => navigator.GetAsync(new NumberTuery()));
         await AdvanceToEndOfTimeoutAsync(outcome, remaining: HandlerTimeout);
         (await GetFailureAsync<MultipleHandlersForTypermediaTypeException>(outcome)).Message.Must().Contain(ServerDeclaration.Id.ToString()).Contain(OtherServerDeclaration.Id.ToString());
      }
   }
}
