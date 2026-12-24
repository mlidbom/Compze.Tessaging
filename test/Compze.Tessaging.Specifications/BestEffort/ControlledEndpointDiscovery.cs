using Compze.DependencyInjection;
using Compze.Hosting.SameMachine;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.Exceptions;
using Compze.Tessaging.Tests.Infrastructure.Hosting;
using Microsoft.Extensions.Time.Testing;

namespace Compze.Tessaging.Specifications.BestEffort;

///<summary>Controls which addresses a real registry advertises to one endpoint. A tuery served only by each
/// advertised peer witnesses whether the discovering endpoint has installed or retired its route.</summary>
sealed class ControlledEndpointDiscovery : IDisposable
{
   readonly TemporaryEndpointRegistry _registry;
   internal InterprocessEndpointRegistry Registry => _registry.Registry;
   Peer[] _advertised = [];

   internal ControlledEndpointDiscovery() : this(TimeProvider.System) {}

   ///<summary>The interval at which an endpoint reconciles its connections with the registry passes on <paramref name="clock"/>. Announcing<br/>
   /// and retracting an address usually has it reconcile them at once, also while the clock stands still. But it misses a change that comes just before it begins to wait<br/>
   /// for one, until the interval has passed. So a specification whose clock stands still waits with <see cref="ReconcileUntilCompletedAsync"/>.</summary>
   internal ControlledEndpointDiscovery(TimeProvider clock)
   {
      _registry = new TemporaryEndpointRegistry(clock);
      _fakeClock = clock as FakeTimeProvider;
   }

   readonly FakeTimeProvider? _fakeClock;

   ///<summary>Has every endpoint and client that discovers through the registry reconcile its connections with it, as they do every second, until<br/>
   /// <paramref name="task"/> has completed. For a registry on a clock that stands still.</summary>
   internal async Task ReconcileUntilCompletedAsync(Task task)
   {
      await ReconcileUntilAsync(() => task.IsCompleted);
      await task;
   }

   ///<summary>As <see cref="ReconcileUntilCompletedAsync"/>, until <paramref name="condition"/> holds.</summary>
   internal async Task ReconcileUntilAsync(Func<bool> condition)
   {
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
      while(!condition())
      {
         _fakeClock!.Advance(TimeSpan.FromSeconds(1));
         await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);
      }
   }

   internal sealed class Peer(Endpoint endpoint, Type tuery, EndpointAddress? via = null)
   {
      internal EndpointId Id { get; } = endpoint.ServiceLocator.Resolve<EndpointConfiguration>().Id;
      internal EndpointAddress Address { get; } = via ?? endpoint.Address!;
      internal Type Tuery { get; } = tuery;
   }

   internal Task DiscoverAsync(IEndpoint observer, params Peer[] peers) =>
      DiscoverAsync((peer, cancellationToken) => observer.AwaitReadinessAsync(ReadinessTypes.From(peer.Tuery), cancellationToken),
                    (tuery, cancellationToken) => AwaitRetiredRouteAsync(observer, tuery, cancellationToken),
                    peers);

   ///<summary>Has the registry advertise <paramref name="peers"/>, and waits until the observer has connected to them, and has retired the routes to those<br/>
   /// that it advertises no more.</summary>
   ///<param name="awaitDiscovered">Completes once the observer has connected to a peer.</param>
   ///<param name="awaitRetired">Completes once the observer has no route for a tuery.</param>
   ///<param name="peers">Every peer that the registry is to advertise.</param>
   internal async Task DiscoverAsync(Func<Peer, CancellationToken, Task> awaitDiscovered, Func<Type, CancellationToken, Task> awaitRetired, params Peer[] peers)
   {
      var removed = _advertised.Where(old => peers.All(it => it.Id != old.Id)).ToList();
      foreach(var peer in removed) Registry.RetractEndpointAddress(peer.Id, peer.Address);
      foreach(var peer in peers) Registry.AnnounceEndpointAddress(peer.Id, peer.Address);
      _advertised = peers;

      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
      foreach(var peer in removed)
         if(peers.All(it => it.Tuery != peer.Tuery))
            await awaitRetired(peer.Tuery, timeout.Token);
      foreach(var peer in peers)
         await awaitDiscovered(peer, timeout.Token);
   }

   internal static async Task AwaitRetiredRouteAsync(IEndpoint observer, Type tuery, CancellationToken cancellationToken)
   {
      while(await HasRouteAsync(observer, tuery, cancellationToken)) await Task.Yield();
   }

   ///<summary>Whether <paramref name="observer"/> has a route for <paramref name="tuery"/> at this moment. It waits for nothing, whatever clock the<br/>
   /// observer runs on.</summary>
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
