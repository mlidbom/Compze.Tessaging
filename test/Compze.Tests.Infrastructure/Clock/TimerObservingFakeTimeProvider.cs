using Compze.Threading;
using Microsoft.Extensions.Time.Testing;

namespace Compze.Tests.Infrastructure.Clock;

public abstract class TimerObservingFakeTimeProvider : FakeTimeProvider
{
   readonly IMonitor _monitor = IMonitor.New();
   readonly List<(Func<TimeSpan, bool> IsAwaitedDueTime, TaskCompletionSource Created)> _awaitedTimers = [];

   private protected TimerObservingFakeTimeProvider() : base(DateTimeOffset.UtcNow) {}

   public Task AwaitTimerCreationAsync(TimeSpan dueTime) => AwaitTimerCreationAsync(it => it == dueTime);

   ///<summary>Use this overload for a timer whose due time is what remains of a timeout, such as the timer of a wait for a condition.<br/>
   /// The clock can advance between the start of the wait and the creation of the timer. The due time is then slightly shorter than<br/>
   /// the timeout.</summary>
   public Task AwaitTimerCreationAsync(Func<TimeSpan, bool> isAwaitedDueTime) => _monitor.Locked(() =>
   {
      var created = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      _awaitedTimers.Add((isAwaitedDueTime, created));
      return created.Task;
   });

   public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
   {
      var timer = base.CreateTimer(callback, state, dueTime, period);
      foreach(var created in _monitor.Locked(() => RemoveMatchingTimerWaiters(dueTime))) created.TrySetResult();
      return timer;
   }

   List<TaskCompletionSource> RemoveMatchingTimerWaiters(TimeSpan dueTime)
   {
      var matchingWaiters = _awaitedTimers.Where(it => it.IsAwaitedDueTime(dueTime)).Select(it => it.Created).ToList();
      _awaitedTimers.RemoveAll(it => it.IsAwaitedDueTime(dueTime));
      return matchingWaiters;
   }
}
