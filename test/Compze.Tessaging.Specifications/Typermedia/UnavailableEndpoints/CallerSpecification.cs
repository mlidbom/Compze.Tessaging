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

///<summary>The Caller, an endpoint or a program with a <see cref="Compze.Tessaging.Typermedia.Client.TypermediaClient"/>, calls endpoints. It discovers them through a<br/>
/// registry that lists only what the specification announces there. The Caller's clock stands still unless a fact advances it, so no wait of the Caller's ends<br/>
/// by itself.</summary>
///<remarks>A fact that holds for both kinds of caller has the attribute <see cref="PCTForEachCallerAttribute"/>. One that needs what only an endpoint has, such as a<br/>
/// handler, has <see cref="Compze.Tests.Infrastructure.XUnit.PCTAttribute"/>.</remarks>
public abstract class CallerSpecification : UniversalTestBase
{
   private protected static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(30);

   ///<summary>The Caller's handler-availability timeout.</summary>
   private protected static TimeSpan HandlerTimeout => UnavailableEndpoints.Caller.HandlerTimeout;

   readonly FakeTimeProvider _registryClock = new();

   private protected CallerSpecification()
   {
      Discovery = new ControlledEndpointDiscovery(_registryClock);
      Caller = UnavailableEndpoints.Caller.Create(Clock, Discovery);
   }

   ///<summary>What the specification disposes, in order, once it has disposed the Caller.</summary>
   private protected List<IAsyncDisposable> Disposables { get; } = [];
   private protected CallerClock Clock { get; } = new();
   private protected ControlledEndpointDiscovery Discovery { get; }
   private protected Caller Caller { get; }
   private protected IRemotableTypermediaNavigator Navigator => Caller.Navigator;

   ///<summary>The declaration of a Caller that is an endpoint.</summary>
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

   private protected Task DiscoverAsync(params ControlledEndpointDiscovery.Peer[] peers) => ReconcileUntilCompletedAsync(Discovery.DiscoverAsync(Caller.AwaitDiscoveredAsync, Caller.AwaitRetiredAsync, peers));

   ///<summary>Has the Caller reconcile its connections with its registry, as it does every second, until <paramref name="task"/> has completed.</summary>
   private protected async Task ReconcileUntilCompletedAsync(Task task)
   {
      await ReconcileUntilAsync(() => task.IsCompleted);
      await task;
   }

   private protected async Task ReconcileUntilAsync(Func<bool> condition)
   {
      using var timeout = new CancellationTokenSource(WaitTimeout);
      while(!condition())
      {
         _registryClock.Advance(TimeSpan.FromSeconds(1));
         await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);
      }
   }

   ///<summary>Starts a call to the Caller's own handler, which calls the Server once <see cref="AllowCallersHandlerToCallTheServer"/> lets it.</summary>
   private protected async Task<Task> StartCallToCallersHandlerAsync()
   {
      var call = ExternalCall.Start(((CallingEndpoint)Caller).Endpoint, navigator => navigator.GetAsync(new AddTuery()));
      Disposables.Add(call);
      await CallerDeclaration.HandlerBegun.Task.WaitAsync(WaitTimeout);
      return call.Outcome;
   }

   private protected void AllowCallersHandlerToCallTheServer() => CallerDeclaration.ServerCallAllowed.TrySetResult();

   private protected Task AwaitCallersHandlerCallingTheServerAsync() => CallerDeclaration.ServerCallStarted.Task.WaitAsync(WaitTimeout);

   ///<summary>Waits until a call of the Caller's waits for an endpoint, after having been sent in vain if it has been sent, or <paramref name="call"/> has ended.</summary>
   ///<param name="call">The call, or one to the Caller's handler, which makes it.</param>
   ///<param name="waitsBefore">How many waits had begun on <see cref="Clock"/> before the one that this waits for.</param>
   private protected Task AwaitWaitingForEndpointAsync(Task call, int waitsBefore) => Clock.AwaitTimedWaitAsync(after: waitsBefore, unlessEnded: call);

   private protected static void AssertStillWaiting(Task call) => (call.IsCompleted ? $"The call ended: {call.Exception?.InnerException}" : "waiting").Must().Be("waiting");

   ///<summary>Waits until a call of the Caller's waits for another endpoint with <paramref name="remaining"/> left of the handler-availability timeout,<br/>
   /// and advances the clock to the timeout's end. Asserts that <paramref name="call"/> still waits one second before it.</summary>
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
