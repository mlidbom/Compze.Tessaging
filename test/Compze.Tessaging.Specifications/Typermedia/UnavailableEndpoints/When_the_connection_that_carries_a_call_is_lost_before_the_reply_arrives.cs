using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Typermedia;

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public abstract partial class When_the_connection_that_carries_a_call_is_lost_before_the_reply_arrives : ReplacedServerSpecification
{
   DeliveryRelay _relay = null!;

   protected override async Task<EndpointAddress> GetDiscoveredAddressAsync(BestEffortEndpoint server)
   {
      _relay = await StartRelayAsync(server);
      return _relay.Address;
   }

   DeliveryRelay.Interruption HoldNextReply() => _relay.Interrupt(DeliveryRelay.Exchange.Other, DeliveryRelay.ExchangePhase.Reply);

   async Task<CallAwaitingReply<TResult>> StartCallAndHoldReplyAsync<TResult>(Func<IRemotableTypermediaNavigator, Task<TResult>> call)
   {
      var reply = HoldNextReply();
      var outcome = call(Navigator);
      await reply.Arrived;
      return new CallAwaitingReply<TResult>(outcome, reply);
   }

   private protected override async Task<Task<TResult>> StartWaitingCallAsync<TResult>(Func<IRemotableTypermediaNavigator, Task<TResult>> call)
   {
      var outcome = (await StartCallAndHoldReplyAsync(call)).Outcome;
      var previousTimedWaitCount = Clock.StartedTimedWaitCount;
      _relay.Block().EndConnections();
      await AwaitCallWaitingForEndpointAsync(outcome, previousTimedWaitCount);
      AssertStillWaiting(outcome);
      return outcome;
   }

   sealed class CallAwaitingReply<TResult>(Task<TResult> outcome, DeliveryRelay.Interruption reply)
   {
      readonly DeliveryRelay.Interruption _reply = reply;
      internal Task<TResult> Outcome { get; } = outcome;
      internal void LoseConnection() => _reply.Drop();
      internal void ForwardReply() => _reply.Forward();
   }
}
