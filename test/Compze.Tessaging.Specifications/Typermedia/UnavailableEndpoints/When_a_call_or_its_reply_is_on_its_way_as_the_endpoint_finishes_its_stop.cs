using Compze.Must;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure.Clock;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

///<summary>The Caller discovers the Server through a relay, which holds a call, or the reply to it, while the Server stops. When the relay lets it<br/>
/// go on, the Server has finished everything else, and waits only for its callers to close their connections.</summary>
///<remarks>Until 2026-12-24 the Server closed its connections at that point, and the Caller couldn't know whether the call had been executed.</remarks>
public abstract class When_a_call_or_its_reply_is_on_its_way_as_the_endpoint_finishes_its_stop : ReplacedServerSpecification
{
   static readonly TimeSpan ClientCloseTimeout = TimeSpan.FromSeconds(5);

   readonly RunningFakeTimeProvider _serverClock = new();
   protected override TimeProvider ServerClock => _serverClock;
   DeliveryRelay _relay = null!;

   protected override async Task<EndpointAddress> GetDiscoveredAddressAsync(BestEffortEndpoint server)
   {
      _relay = await StartRelayAsync(server);
      return _relay.Address;
   }

   protected override async Task DisposeAsyncInternal()
   {
      await base.DisposeAsyncInternal();
      _serverClock.Dispose();
   }

   ///<summary>Starts <paramref name="call"/>, and has the Server stop while the relay holds the call, or the reply to it. Returns once the Server<br/>
   /// waits only for its callers.</summary>
   async Task<HeldCall<TResult>> HoldWhileTheServerStopsAsync<TResult>(DeliveryRelay.At held, Func<IRemotableTypermediaNavigator, Task<TResult>> call)
   {
      var interruption = _relay.Interrupt(DeliveryRelay.Exchange.Other, held);
      var outcome = call(Navigator);
      await interruption.Arrived;
      var waitingForCallers = _serverClock.AwaitTimerCreationAsync(ClientCloseTimeout);
      var stopping = Server.Endpoint.StopAsync();
      await waitingForCallers.WaitAsync(WaitTimeout);
      stopping.IsCompleted.Must().BeFalse();
      return new HeldCall<TResult>(outcome, interruption, stopping);
   }

   sealed class HeldCall<TResult>(Task<TResult> outcome, DeliveryRelay.Interruption interruption, Task serversStop)
   {
      internal Task<TResult> Outcome { get; } = outcome;
      internal DeliveryRelay.Interruption Interruption { get; } = interruption;
      internal Task ServersStop { get; } = serversStop;
   }

   public class and_the_call_then_arrives : When_a_call_or_its_reply_is_on_its_way_as_the_endpoint_finishes_its_stop
   {
      async Task AssertExecutedOnceByTheNextProcessAsync<TResult>(string tessageType, Func<IRemotableTypermediaNavigator, Task<TResult>> call)
      {
         var held = await HoldWhileTheServerStopsAsync(DeliveryRelay.At.Request, call);
         held.Interruption.Forward();
         await held.ServersStop.WaitAsync(WaitTimeout);
         AssertStillWaiting(held.Outcome);

         var next = await StartServerInstanceAsync();
         await DiscoverNextProcessAsync(next);
         await held.Outcome.WaitAsync(WaitTimeout);
         next.Executed.Must().SequenceEqual([tessageType]);
         Server.Executed.Must().BeEmpty();
      }

      [PCTForEachCaller] public Task the_next_process_executes_an_asynchronous_tuery_once() =>
         AssertExecutedOnceByTheNextProcessAsync(nameof(NumberTuery), navigator => navigator.GetAsync(new NumberTuery()));

      [PCTForEachCaller] public Task the_next_process_executes_a_synchronous_tuery_once() =>
         AssertExecutedOnceByTheNextProcessAsync(nameof(NumberTuery), navigator => CallSynchronously(() => navigator.Get(new NumberTuery())));

      [PCTForEachCaller] public Task the_next_process_executes_an_asynchronous_tommand_once() =>
         AssertExecutedOnceByTheNextProcessAsync(nameof(RecordNumberTommand), navigator => navigator.PostAsync(RecordNumberTommand.Create(1)));

      [PCTForEachCaller] public Task the_next_process_executes_a_synchronous_tommand_once() =>
         AssertExecutedOnceByTheNextProcessAsync(nameof(RecordNumberTommand), navigator => CallSynchronously(() => navigator.Post(RecordNumberTommand.Create(1))));
   }

   public class and_the_reply_then_arrives : When_a_call_or_its_reply_is_on_its_way_as_the_endpoint_finishes_its_stop
   {
      [PCTForEachCaller] public async Task the_caller_gets_the_result_of_a_tommand_that_was_executed_once()
      {
         var held = await HoldWhileTheServerStopsAsync(DeliveryRelay.At.Reply, navigator => navigator.PostAsync(RecordNumberTommand.Create(42)));
         held.Interruption.Forward();

         (await held.Outcome.WaitAsync(WaitTimeout)).Value.Must().Be(42);
         await held.ServersStop.WaitAsync(WaitTimeout);
         Server.Executed.Must().SequenceEqual([nameof(RecordNumberTommand)]);
      }
   }

   public class and_it_does_not_arrive_within_the_five_seconds_that_the_server_waits : When_a_call_or_its_reply_is_on_its_way_as_the_endpoint_finishes_its_stop
   {
      [PCTForEachCaller] public async Task the_server_stops_and_the_caller_of_a_tommand_is_told_that_its_outcome_is_unknown()
      {
         var held = await HoldWhileTheServerStopsAsync(DeliveryRelay.At.Request, navigator => navigator.PostAsync(RecordNumberTommand.Create(1)));
         _serverClock.Advance(ClientCloseTimeout);
         await held.ServersStop.WaitAsync(WaitTimeout);

         held.Interruption.Drop();
         await GetFailureAsync<TessageOutcomeUnknownException>(held.Outcome);
      }
   }
}
