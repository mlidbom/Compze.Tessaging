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

///<summary>Calls the Server: an endpoint or a program with a <see cref="TypermediaClient"/>, as the fact says (<see cref="PCTForEachCallerAttribute"/>).</summary>
abstract class Caller : IAsyncDisposable
{
   ///<summary>The caller's handler-availability timeout.</summary>
   internal static readonly TimeSpan HandlerTimeout = TimeSpan.FromMinutes(1);

   internal static Caller Create(CallerClock clock, ControlledEndpointDiscovery discovery) =>
      PCTForEachCallerAttribute.Caller == CallerKind.Endpoint ? new CallingEndpoint(clock, discovery) : new CallingClient(clock, discovery);

   internal abstract IRemotableTypermediaNavigator Navigator { get; }
   internal abstract Task StartAsync();

   ///<summary>Completes once the caller, which has been started, has tried every address that was registered then: what is announced from now on isn't among them. The<br/>
   /// handler-availability timeout of its calls counts from the beginning of a wait from then on.</summary>
   internal abstract Task AwaitFirstDiscoveryAsync();

   ///<summary>Completes once the caller is connected to <paramref name="peer"/>.</summary>
   internal abstract Task AwaitDiscoveredAsync(ControlledEndpointDiscovery.Peer peer, CancellationToken cancellationToken);

   ///<summary>Completes once the caller is connected to no endpoint that handles <paramref name="tuery"/>.</summary>
   internal abstract Task AwaitRetiredAsync(Type tuery, CancellationToken cancellationToken);

   ///<summary>Stops the endpoint, or disposes the client.</summary>
   internal abstract Task StopAsync();
   public abstract ValueTask DisposeAsync();
}

sealed class CallingEndpoint : Caller
{
   internal CallingEndpoint(CallerClock clock, ControlledEndpointDiscovery discovery)
   {
      Declaration = new CallerDeclaration(clock);
      Endpoint = Declaration.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment(discovery));
   }

   internal CallerDeclaration Declaration { get; }
   internal BestEffortEndpoint Endpoint { get; }
   internal override IRemotableTypermediaNavigator Navigator => Endpoint.ServiceLocator.Resolve<IRemotableTypermediaNavigator>();

   internal override Task StartAsync() => Endpoint.StartAsync();
   internal override Task AwaitFirstDiscoveryAsync() => Task.CompletedTask; //It's part of the start.
   internal override Task AwaitDiscoveredAsync(ControlledEndpointDiscovery.Peer peer, CancellationToken cancellationToken) => Endpoint.AwaitReadinessAsync(ReadinessTypes.From(peer.Tuery), cancellationToken);
   internal override Task AwaitRetiredAsync(Type tuery, CancellationToken cancellationToken) => ControlledEndpointDiscovery.AwaitRetiredRouteAsync(Endpoint, tuery, cancellationToken);
   internal override Task StopAsync() => Endpoint.StopAsync();
   public override ValueTask DisposeAsync() => Endpoint.DisposeAsync();
}

///<summary>Nothing but its calls shows what a client is connected to, so this calls the Server and the OtherServer to find out, with tueries that they don't count.</summary>
sealed class CallingClient : Caller
{
   readonly CallerClock _clock;
   readonly TypermediaClient _client;
   readonly HashSet<EndpointAddress> _discovered = [];

   internal CallingClient(CallerClock clock, ControlledEndpointDiscovery discovery)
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

   ///<summary>A call's wait counts on the clock only once the client has tried every address that was registered as it was built.</summary>
   internal override Task AwaitFirstDiscoveryAsync() => IsAnsweredAsync(isServer: true, CancellationToken.None);

   ///<summary>Calls a peer only when it hasn't been discovered at its address before: a peer that stops would reject the call, and the client would call it no more.</summary>
   internal override async Task AwaitDiscoveredAsync(ControlledEndpointDiscovery.Peer peer, CancellationToken cancellationToken)
   {
      if(_discovered.Add(peer.Address)) await CallAsync(isServer: peer.Id == ServerDeclaration.Id, cancellationToken);
   }

   Task<TueryResult> CallAsync(bool isServer, CancellationToken cancellationToken) =>
      isServer ? Navigator.GetAsync(new LateEndpointTuery(), cancellationToken) : Navigator.GetAsync(new SecondEndpointOnlyTuery(), cancellationToken);

   internal override async Task AwaitRetiredAsync(Type tuery, CancellationToken cancellationToken)
   {
      _discovered.Clear();
      while(await IsAnsweredAsync(isServer: tuery != typeof(SecondEndpointOnlyTuery), cancellationToken)) {}
   }

   ///<summary>Whether a call is answered at once. If it isn't, returns once it waits on the clock for an endpoint, and has it wait no more.</summary>
   async Task<bool> IsAnsweredAsync(bool isServer, CancellationToken cancellationToken)
   {
      using var call = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      var waits = _clock.TimedWaitsBegun;
      var answer = CallAsync(isServer, call.Token);
      await _clock.AwaitTimedWaitAsync(after: waits, unlessEnded: answer);
      if(answer.IsCompleted)
      {
         await answer;
         return true;
      }
      await call.CancelAsync();
      await ((Task)answer).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
      return false;
   }

   internal override Task StopAsync() => _client.DisposeAsync().AsTask();
   public override ValueTask DisposeAsync() => _client.DisposeAsync();
}
