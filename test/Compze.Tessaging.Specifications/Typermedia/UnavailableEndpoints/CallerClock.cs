using Compze.Threading;
using Microsoft.Extensions.Time.Testing;

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

sealed class CallerClock : FakeTimeProvider
{
   static readonly WaitTimeout TimedWaitTimeout = WaitTimeout.Seconds(30);

   readonly IAwaitableMonitor _monitor = IAwaitableMonitor.New();
   readonly HashSet<TimedWait> _timedWaits = [];
   int _timedWaitsBegun;

   internal int TimedWaitsBegun => _monitor.Read(() => _timedWaitsBegun);

   internal async Task AwaitTimedWaitAsync(int after, Task unlessEnded)
   {
      _ = unlessEnded.ContinueWith(_ => _monitor.Update(() => {}), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
      if(!await _monitor.TryAwaitAsync(() => _timedWaitsBegun > after || unlessEnded.IsCompleted, waitTimeout: TimedWaitTimeout))
         throw new TimeoutException("The call neither waited for an endpoint nor ended.");
   }

   internal async Task AwaitTimedWaitAsync(TimeSpan timeLeft)
   {
      if(!await _monitor.TryAwaitAsync(() => _timedWaits.Any(it => it.EndsAt == GetUtcNow() + timeLeft), waitTimeout: TimedWaitTimeout))
         throw new TimeoutException($"No wait with {timeLeft} left began on the Caller's clock.");
   }

   public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
   {
      var timer = base.CreateTimer(callback, state, dueTime, period);
      if(dueTime == Timeout.InfiniteTimeSpan) return timer;

      var timedWait = new TimedWait(this, endsAt: GetUtcNow() + dueTime, timer);
      _monitor.Update(() =>
      {
         _timedWaits.Add(timedWait);
         _timedWaitsBegun++;
      });
      return timedWait;
   }

   void OnEnded(TimedWait timedWait) => _monitor.Update(() => { _timedWaits.Remove(timedWait); });

   sealed class TimedWait(CallerClock clock, DateTimeOffset endsAt, ITimer timer) : ITimer
   {
      readonly CallerClock _clock = clock;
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
