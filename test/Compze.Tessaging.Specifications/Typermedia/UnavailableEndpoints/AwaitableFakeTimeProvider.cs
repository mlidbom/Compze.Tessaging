using Compze.Threading;
using Microsoft.Extensions.Time.Testing;

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

sealed class AwaitableFakeTimeProvider : FakeTimeProvider
{
   static readonly WaitTimeout TimedWaitTimeout = WaitTimeout.Seconds(30);

   readonly IAwaitableMonitor _monitor = IAwaitableMonitor.New();
   readonly HashSet<TimedWait> _timedWaits = [];
   int _startedTimedWaitCount;

   internal int StartedTimedWaitCount => _monitor.Read(() => _startedTimedWaitCount);

   internal async Task AwaitTimedWaitAsync(int previousCount, Task call)
   {
      _ = call.ContinueWith(_ => _monitor.Update(() => {}), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
      if(!await _monitor.TryAwaitAsync(() => _startedTimedWaitCount > previousCount || call.IsCompleted, waitTimeout: TimedWaitTimeout))
         throw new TimeoutException("The call neither waited for an endpoint nor ended.");
   }

   internal async Task AwaitTimedWaitAsync(TimeSpan remaining)
   {
      if(!await _monitor.TryAwaitAsync(() => _timedWaits.Any(it => it.EndsAt == GetUtcNow() + remaining), waitTimeout: TimedWaitTimeout))
         throw new TimeoutException($"No wait with {remaining} left began on this clock.");
   }

   public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
   {
      var timer = base.CreateTimer(callback, state, dueTime, period);
      if(dueTime == Timeout.InfiniteTimeSpan) return timer;

      var timedWait = new TimedWait(this, endsAt: GetUtcNow() + dueTime, timer);
      _monitor.Update(() =>
      {
         _timedWaits.Add(timedWait);
         _startedTimedWaitCount++;
      });
      return timedWait;
   }

   void OnEnded(TimedWait timedWait) => _monitor.Update(() => { _timedWaits.Remove(timedWait); });

   sealed class TimedWait(AwaitableFakeTimeProvider clock, DateTimeOffset endsAt, ITimer timer) : ITimer
   {
      readonly AwaitableFakeTimeProvider _clock = clock;
      readonly ITimer _timer = timer;
      internal DateTimeOffset EndsAt { get; } = endsAt;

      public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException("A wait sets its timer once, as it creates it.");

      public void Dispose()
      {
         _clock.OnEnded(this);
         _timer.Dispose();
      }

      public ValueTask DisposeAsync()
      {
         _clock.OnEnded(this);
         return _timer.DisposeAsync();
      }
   }
}
