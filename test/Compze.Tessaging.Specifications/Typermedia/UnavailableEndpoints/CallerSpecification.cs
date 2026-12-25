using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Microsoft.Extensions.Time.Testing;
using static Compze.Must.MustActions;

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public abstract class CallerSpecification : UniversalTestBase
{
   private protected static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(30);

   private protected static TimeSpan HandlerTimeout => UnavailableEndpoints.Caller.HandlerTimeout;

   private protected CallerSpecification()
   {
      Discovery = new ControlledEndpointDiscovery(new FakeTimeProvider());
      Caller = UnavailableEndpoints.Caller.Create(Clock, Discovery);
   }

   private protected List<IAsyncDisposable> Disposables { get; } = [];
   private protected CallerClock Clock { get; } = new();
   private protected ControlledEndpointDiscovery Discovery { get; }
   private protected Caller Caller { get; }
   private protected IRemotableTypermediaNavigator Navigator => Caller.Navigator;

   CallerDeclaration CallerDeclaration => ((CallingEndpoint)Caller).Declaration;

   protected override async Task InitializeAsyncInternal()
   {
      await Caller.StartAsync();
      await Caller.AwaitFirstDiscoveryAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      if(Caller is CallingEndpoint) AllowCallersHandlerToCallTheServer();
      Clock.Advance(TimeSpan.FromDays(1)); //Disposing the Caller would wait for a call that a failed fact left waiting for the clock.
      await Caller.DisposeAsync();
      foreach(var disposable in Disposables) await disposable.DisposeAsync();
      Discovery.Dispose();
   }

   private protected async Task<ServerInstance> StartServerInstanceAsync(TimeProvider? clock = null)
   {
      var instance = await ServerInstance.StartAsync(clock);
      Disposables.Add(instance);
      return instance;
   }

   private protected async Task<BestEffortEndpoint> StartOtherServerAsync(OtherServerDeclaration declaration)
   {
      var endpoint = declaration.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment());
      Disposables.Add(endpoint);
      await endpoint.StartAsync();
      return endpoint;
   }

   private protected Task DiscoverAsync(params ControlledEndpointDiscovery.Peer[] peers) => ReconcileUntilCompletedAsync(Discovery.DiscoverAsync(Caller.AwaitDiscoveredAsync, Caller.AwaitRouteRetiredAsync, peers));

   private protected Task ReconcileUntilCompletedAsync(Task task) => Discovery.ReconcileUntilCompletedAsync(task);
   private protected Task ReconcileUntilAsync(Func<bool> condition) => Discovery.ReconcileUntilAsync(condition);

   private protected async Task<Task> StartCallToCallersHandlerAsync()
   {
      var call = ExternalCall.Start(((CallingEndpoint)Caller).Endpoint, navigator => navigator.GetAsync(new AddTuery()));
      Disposables.Add(call);
      await CallerDeclaration.HandlerBegun.Task.WaitAsync(WaitTimeout);
      return call.Outcome;
   }

   private protected void AllowCallersHandlerToCallTheServer() => CallerDeclaration.ServerCallAllowed.TrySetResult();

   private protected Task AwaitCallersHandlerCallingTheServerAsync() => CallerDeclaration.ServerCallStarted.Task.WaitAsync(WaitTimeout);

   private protected Task AwaitWaitingForEndpointAsync(Task call, int waitsBefore) => Clock.AwaitTimedWaitAsync(after: waitsBefore, unlessEnded: call);

   private protected static void AssertStillWaiting(Task call) => (call.IsCompleted ? $"The call ended: {call.Exception?.InnerException}" : "waiting").Must().Be("waiting");

   private protected async Task AdvanceToEndOfTimeoutAsync(Task call, TimeSpan remaining)
   {
      await Clock.AwaitTimedWaitAsync(remaining);
      Clock.Advance(remaining - TimeSpan.FromSeconds(1));
      AssertStillWaiting(call);
      Clock.Advance(TimeSpan.FromSeconds(1));
   }

   private protected static Task<TResult> CallSynchronously<TResult>(Func<TResult> call) => Task.Run(call);

   private protected static async Task<TException> GetFailureAsync<TException>(Task call) where TException : Exception =>
      (await InvokingAsync(() => call.WaitAsync(WaitTimeout)).Must().ThrowAsync<TException>()).Which;
}
