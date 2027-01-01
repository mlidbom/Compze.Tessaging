using Compze.DependencyInjection;
using Compze.Internals.Testing;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.Typermedia.Client;
using Compze.Tests.Infrastructure.Matrix;

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

abstract class Caller : IAsyncDisposable
{
   internal static readonly TimeSpan HandlerTimeout = TimeSpan.FromMinutes(1);

   internal static Caller Create(AwaitableFakeTimeProvider clock, ControlledEndpointDiscovery discovery) =>
      PCTForEachCallerAttribute.Caller == CallerKind.Endpoint ? new CallingEndpoint(clock, discovery) : new CallingClient(clock, discovery);

   internal abstract IRemotableTypermediaNavigator Navigator { get; }
   internal abstract Task StartAsync();

   internal abstract Task AwaitFirstDiscoveryAsync();

   internal abstract Task AwaitDiscoveredAsync(ControlledEndpointDiscovery.Peer peer, CancellationToken cancellationToken);

   internal abstract Task AwaitRouteRetiredAsync(Type tuery, CancellationToken cancellationToken);

   internal abstract Task StopAsync();
   public abstract ValueTask DisposeAsync();
}

sealed class CallingEndpoint : Caller
{
   internal CallingEndpoint(AwaitableFakeTimeProvider clock, ControlledEndpointDiscovery discovery)
   {
      Declaration = new CallerDeclaration(clock);
      Endpoint = Declaration.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment(discovery));
   }

   internal CallerDeclaration Declaration { get; }
   internal BestEffortEndpoint Endpoint { get; }
   internal override IRemotableTypermediaNavigator Navigator => Endpoint.ServiceLocator.Resolve<IRemotableTypermediaNavigator>();

   internal override Task StartAsync() => Endpoint.StartAsync();
   internal override Task AwaitFirstDiscoveryAsync() => Task.CompletedTask; //The first discovery is part of the start.
   internal override Task AwaitDiscoveredAsync(ControlledEndpointDiscovery.Peer peer, CancellationToken cancellationToken) => Endpoint.AwaitReadinessAsync(ReadinessTypes.From(peer.Tuery), cancellationToken);
   internal override Task AwaitRouteRetiredAsync(Type tuery, CancellationToken cancellationToken) => ControlledEndpointDiscovery.AwaitRouteRetiredAsync(Endpoint, tuery, cancellationToken);
   internal override Task StopAsync() => Endpoint.StopAsync();
   public override ValueTask DisposeAsync() => Endpoint.DisposeAsync();
}

sealed class CallingClient : Caller
{
   readonly AwaitableFakeTimeProvider _clock;
   readonly TypermediaClient _client;
   readonly HashSet<EndpointAddress> _discovered = [];

   internal CallingClient(AwaitableFakeTimeProvider clock, ControlledEndpointDiscovery discovery)
   {
      _clock = clock;
      _client = MatrixTypermediaClient.Build(discovery.Registry, registrar =>
      {
         registrar.RequireTessagingSpecificationTypeMappings();
         registrar.Register(Singleton.For<TimeProvider>().Instance(clock));
      }, HandlerTimeout);
   }

   internal override IRemotableTypermediaNavigator Navigator => _client.Navigator;
   internal override Task StartAsync() => Task.CompletedTask;

   internal override Task AwaitFirstDiscoveryAsync() => TryCallAsync(isServer: true, CancellationToken.None);

   internal override async Task AwaitDiscoveredAsync(ControlledEndpointDiscovery.Peer peer, CancellationToken cancellationToken)
   {
      if(_discovered.Add(peer.Address)) await CallAsync(isServer: peer.Id == ServerDeclaration.Id, cancellationToken);
   }

   Task<TueryResult> CallAsync(bool isServer, CancellationToken cancellationToken) =>
      isServer ? Navigator.GetAsync(new LateEndpointTuery(), cancellationToken) : Navigator.GetAsync(new SecondEndpointOnlyTuery(), cancellationToken);

   internal override async Task AwaitRouteRetiredAsync(Type tuery, CancellationToken cancellationToken)
   {
      _discovered.Clear();
      while(await TryCallAsync(isServer: tuery != typeof(SecondEndpointOnlyTuery), cancellationToken)) {}
   }

   async Task<bool> TryCallAsync(bool isServer, CancellationToken cancellationToken)
   {
      using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      var previousTimedWaitCount = _clock.StartedTimedWaitCount;
      var call = CallAsync(isServer, cancellation.Token);
      await _clock.AwaitTimedWaitAsync(previousTimedWaitCount, call);
      if(call.IsCompleted)
      {
         await call;
         return true;
      }
      await cancellation.CancelAsync();
      await ((Task)call).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
      return false;
   }

   internal override Task StopAsync() => _client.DisposeAsync().AsTask();
   public override ValueTask DisposeAsync() => _client.DisposeAsync();
}
