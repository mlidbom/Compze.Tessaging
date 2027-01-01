using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Typermedia;

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public abstract class ReplacedServerSpecification : CallerSpecification
{
   private protected ServerInstance Server { get; private set; } = null!;

   protected virtual TimeProvider ServerClock => TimeProvider.System;

   protected virtual Task<EndpointAddress> GetDiscoveredAddressAsync(BestEffortEndpoint server) => Task.FromResult(server.Address!);

   private protected virtual Task<ServerInstance> StartServerAsync() => StartServerInstanceAsync(ServerClock);

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      Server = await StartServerAsync();
      await DiscoverAsync(new ControlledEndpointDiscovery.Peer(Server.Endpoint, typeof(NumberTuery), await GetDiscoveredAddressAsync(Server.Endpoint)));
   }

   private protected async Task<DeliveryRelay> StartRelayAsync(BestEffortEndpoint server)
   {
      var relay = await DeliveryRelay.StartAsync(server.Address!);
      Disposables.Add(relay);
      return relay;
   }

   private protected Task DiscoverSuccessorAsync(ServerInstance successor) => DiscoverAsync(new ControlledEndpointDiscovery.Peer(successor.Endpoint, typeof(NumberTuery)));

   private protected virtual async Task<Task<TResult>> StartWaitingCallAsync<TResult>(Func<IRemotableTypermediaNavigator, Task<TResult>> call)
   {
      var previousTimedWaitCount = Clock.StartedTimedWaitCount;
      var outcome = call(Navigator);
      await AwaitCallWaitingForEndpointAsync(outcome, previousTimedWaitCount);
      AssertStillWaiting(outcome);
      return outcome;
   }
}
