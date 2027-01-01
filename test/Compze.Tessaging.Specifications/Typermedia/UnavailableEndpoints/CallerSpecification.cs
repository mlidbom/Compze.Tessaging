using Compze.Internals.Logging.Testing;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.FramedConnections;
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
   private protected AwaitableFakeTimeProvider Clock { get; } = new();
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
      if(Caller is CallingEndpoint) AllowCallerHandlerToCallServer();
      Clock.Advance(TimeSpan.FromDays(1)); //If a fact fails, a call may still wait for the clock, and disposing the Caller would wait for it.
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

   private protected async Task<BestEffortEndpoint> StartOtherServerAsync(IBestEffortEndpointDeclaration declaration)
   {
      var endpoint = declaration.Build(TestEnv.DIContainer.CreateTestingContainerBuilder(), new DiscoveryEnvironment());
      Disposables.Add(endpoint);
      await endpoint.StartAsync();
      return endpoint;
   }

   private protected Task DiscoverAsync(params ControlledEndpointDiscovery.Peer[] peers) => ReconcileUntilCompletedAsync(Discovery.DiscoverAsync(Caller.AwaitDiscoveredAsync, Caller.AwaitRouteRetiredAsync, peers));

   private protected Task ReconcileUntilCompletedAsync(Task task) => Discovery.ReconcileUntilCompletedAsync(task);
   private protected Task ReconcileUntilAsync(Func<bool> condition) => Discovery.ReconcileUntilAsync(condition);

   private protected async Task<Task> StartCallToCallerHandlerAsync()
   {
      var call = ExternalCall.Start(((CallingEndpoint)Caller).Endpoint, navigator => navigator.GetAsync(new AddTuery()));
      Disposables.Add(call);
      await CallerDeclaration.HandlerStarted.Task.WaitAsync(WaitTimeout);
      return call.Outcome;
   }

   private protected void AllowCallerHandlerToCallServer() => CallerDeclaration.ServerCallAllowed.TrySetResult();

   private protected Task AwaitCallerHandlerCallingServerAsync() => CallerDeclaration.ServerCallStarted.Task.WaitAsync(WaitTimeout);

   private protected Task AwaitCallWaitingForEndpointAsync(Task call, int previousTimedWaitCount) => Clock.AwaitTimedWaitAsync(previousTimedWaitCount, call);

   private protected static void AssertStillWaiting(Task call) => (call.IsCompleted ? $"The call ended: {call.Exception?.InnerException}" : "waiting").Must().Be("waiting");

   private protected async Task AdvanceToEndOfTimeoutAsync(Task call, TimeSpan remaining)
   {
      await Clock.AwaitTimedWaitAsync(remaining);
      Clock.Advance(remaining - TimeSpan.FromSeconds(1));
      AssertStillWaiting(call);
      Clock.Advance(TimeSpan.FromSeconds(1));
   }

   ///<summary>Whether <paramref name="line"/> has the <paramref name="address"/>, in its text or in its exception: some lines have it only in the exception.</summary>
   private protected static bool HasAddress(IRecordedLogLine line, EndpointAddress address) =>
      $"{line.RenderedMessage} {line.Exception}".Contains($"{address.Uri}", StringComparison.Ordinal);

   private protected static void SkipWhereAddressShowsProtocolVersion() =>
      Xunit.Assert.SkipWhen(FramedConnectionWire.UsesNamedPipes, "The name of a pipe says which version its server speaks, so a process that speaks another version never listens at the same address.");

   private protected static Task<TResult> CallSynchronously<TResult>(Func<TResult> call) => Task.Run(call);

   private protected static async Task<TException> GetFailureAsync<TException>(Task call) where TException : Exception =>
      (await InvokingAsync(() => call.WaitAsync(WaitTimeout)).Must().ThrowAsync<TException>()).Which;
}
