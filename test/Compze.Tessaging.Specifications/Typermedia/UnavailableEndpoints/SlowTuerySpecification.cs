using Compze.Tessaging.Typermedia;

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public abstract class SlowTuerySpecification : ReplacedServerSpecification
{
   private protected static readonly TimeSpan SlowTueryThreshold = TimeSpan.FromSeconds(1);
   private protected static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(30);
   private protected static readonly TimeSpan SuccessorAnnouncementTimeout = TimeSpan.FromMinutes(1);

   private protected AwaitableFakeTimeProvider StopClock { get; } = new();
   protected override TimeProvider ServerClock => StopClock;

   private protected static Task<Greeting> GetGreetingAsync(IRemotableTypermediaNavigator navigator) => navigator.GetAsync(new GreetingTuery { Name = "Greta" });

   private protected static Task<Greeting> GetGreetingSynchronouslyAsync(IRemotableTypermediaNavigator navigator) => CallSynchronously(() => navigator.Get(new GreetingTuery { Name = "Greta" }));

   ///<summary>The handler throws what <paramref name="createCancellationException"/> returns as soon as its token is cancelled.</summary>
   private protected Task<Task<Greeting>> StartTueryAsync(Func<CancellationToken, Exception> createCancellationException) => StartTueryAsync(GetGreetingAsync, createCancellationException);

   private protected Task<Task<Greeting>> StartTueryAsync(Func<IRemotableTypermediaNavigator, Task<Greeting>>? call = null) =>
      StartTueryAsync(call ?? GetGreetingAsync, createCancellationException: it => new OperationCanceledException(it));

   private protected Task<Task<Greeting>> StartTueryThatIgnoresCancellationAsync() => StartTueryAsync(GetGreetingAsync, createCancellationException: null);

   async Task<Task<Greeting>> StartTueryAsync(Func<IRemotableTypermediaNavigator, Task<Greeting>> call, Func<CancellationToken, Exception>? createCancellationException)
   {
      Server.Greeting.CreateCancellationException = createCancellationException;
      var outcome = call(Navigator);
      await Server.Greeting.Started;
      return outcome;
   }

   private protected async Task<Task> StartHandoverAsync()
   {
      var handover = Server.Endpoint.HandOverToSuccessorAsync(SuccessorAnnouncementTimeout);
      await StopClock.AwaitTimedWaitAsync(SlowTueryThreshold);
      await StopClock.AwaitTimedWaitAsync(StopTimeout);
      return handover;
   }
}
