using Compze.DependencyInjection;
using Compze.Hosting.SameMachine;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.Exceptions;
using Compze.Tessaging.Tests.Infrastructure.Hosting;
using Microsoft.Extensions.Time.Testing;

namespace Compze.Tessaging.Specifications.BestEffort;

sealed class ControlledEndpointDiscovery : IDisposable
{
   readonly TemporaryEndpointRegistry _registry;
   internal InterprocessEndpointRegistry Registry => _registry.Registry;
   Peer[] _advertised = [];

   internal ControlledEndpointDiscovery() : this(TimeProvider.System) {}

   internal ControlledEndpointDiscovery(TimeProvider clock)
   {
      _registry = new TemporaryEndpointRegistry(clock);
      _fakeClock = clock as FakeTimeProvider;
   }

   readonly FakeTimeProvider? _fakeClock;

   internal async Task ReconcileUntilCompletedAsync(Task task)
   {
      await ReconcileUntilAsync(() => task.IsCompleted);
      await task;
   }

   internal async Task ReconcileUntilAsync(Func<bool> condition)
   {
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
      while(!condition())
      {
         _fakeClock!.Advance(TimeSpan.FromSeconds(1));
         await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);
      }
   }

   internal sealed class Peer(Endpoint endpoint, Type tuery, EndpointAddress? relayAddress = null)
   {
      internal EndpointId Id { get; } = endpoint.ServiceLocator.Resolve<EndpointConfiguration>().Id;
      internal EndpointAddress Address { get; } = relayAddress ?? endpoint.Address!;
      internal Type Tuery { get; } = tuery;
   }

   internal Task DiscoverAsync(IEndpoint observer, params Peer[] peers) =>
      DiscoverAsync((peer, cancellationToken) => observer.AwaitReadinessAsync(ReadinessTypes.From(peer.Tuery), cancellationToken),
                    (tuery, cancellationToken) => AwaitRouteRetiredAsync(observer, tuery, cancellationToken),
                    peers);

   internal async Task DiscoverAsync(Func<Peer, CancellationToken, Task> awaitDiscovered, Func<Type, CancellationToken, Task> awaitRouteRetired, params Peer[] peers)
   {
      var removed = _advertised.Where(old => peers.All(it => it.Id != old.Id)).ToList();
      foreach(var peer in removed) Registry.RetractEndpointAddress(peer.Id, peer.Address);
      foreach(var peer in peers) Registry.AnnounceEndpointAddress(peer.Id, peer.Address);
      _advertised = peers;

      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
      foreach(var peer in removed)
         if(peers.All(it => it.Tuery != peer.Tuery))
            await awaitRouteRetired(peer.Tuery, timeout.Token);
      foreach(var peer in peers)
         await awaitDiscovered(peer, timeout.Token);
   }

   internal static async Task AwaitRouteRetiredAsync(IEndpoint observer, Type tuery, CancellationToken cancellationToken)
   {
      while(await HasRouteAsync(observer, tuery, cancellationToken)) await Task.Yield();
   }

   internal static async Task<bool> HasRouteAsync(IEndpoint observer, Type tuery, CancellationToken cancellationToken)
   {
      cancellationToken.ThrowIfCancellationRequested();
      try
      {
         await observer.AwaitReadinessAsync(ReadinessTypes.From(tuery), cancellationToken, TimeSpan.Zero);
         return true;
      }
      catch(EndpointNotReadyException) { return false; }
   }

   public void Dispose() => _registry.Dispose();
}
