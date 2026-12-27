using System.Diagnostics;
using Compze.Threading;
using Microsoft.Extensions.Time.Testing;

namespace Compze.Tests.Infrastructure.Clock;

public sealed class RunningFakeTimeProvider : FakeTimeProvider, IDisposable
{
   readonly PeriodicTimer _ticks = new(TimeSpan.FromMilliseconds(10));
   readonly IMonitor _monitor = IMonitor.New();
   readonly List<(Func<TimeSpan, bool> IsAwaitedDueTime, TaskCompletionSource Created)> _awaitedTimers = [];

   public RunningFakeTimeProvider() : base(DateTimeOffset.UtcNow) => _ = Task.Run(AdvanceInRealTimeUntilDisposedAsync);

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

   public async Task AdvanceUntilCompletedAsync(Task task, TimeSpan step)
   {
      var realTime = Stopwatch.StartNew();
      while(!task.IsCompleted)
      {
         if(realTime.Elapsed > TimeSpan.FromMinutes(1)) throw new TimeoutException($"The task had not completed a minute after the clock began to be advanced {step} at a time.");
         Advance(step);
         await task.WaitAsync(TimeSpan.FromMilliseconds(100)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing); //Waits for a tenth of a second, or until the task has completed, whether it succeeded or not.
      }

      await task.ConfigureAwait(false);
   }

   public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
   {
      var timer = base.CreateTimer(callback, state, dueTime, period);
      foreach(var created in _monitor.Locked(() => RemoveMatchingTimerWaiters(dueTime))) created.TrySetResult();
      return timer;
   }

   public void Dispose() => _ticks.Dispose();

   async Task AdvanceInRealTimeUntilDisposedAsync()
   {
      var realTime = Stopwatch.StartNew();
      var previousElapsed = TimeSpan.Zero;
      while(await _ticks.WaitForNextTickAsync().ConfigureAwait(false))
      {
         var elapsed = realTime.Elapsed;
         Advance(elapsed - previousElapsed);
         previousElapsed = elapsed;
      }
   }

   List<TaskCompletionSource> RemoveMatchingTimerWaiters(TimeSpan dueTime)
   {
      var matchingWaiters = _awaitedTimers.Where(it => it.IsAwaitedDueTime(dueTime)).Select(it => it.Created).ToList();
      _awaitedTimers.RemoveAll(it => it.IsAwaitedDueTime(dueTime));
      return matchingWaiters;
   }
}
