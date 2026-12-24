using Compze.Threading;
using Microsoft.Extensions.Time.Testing;

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

///<summary>The Caller's clock, which stands still until a fact advances it. A fact that ends a wait of the Caller's first waits until that wait<br/>
/// counts on the clock: <see cref="AwaitTimedWaitAsync"/>.</summary>
///<remarks>A call determines how much of the timeout is left, and then begins to wait for that long. If a fact advanced the clock between the two,<br/>
/// the wait would count from the later time, on a clock that stands still from then on, and never end.</remarks>
sealed class CallerClock : FakeTimeProvider
{
   static readonly WaitTimeout TimedWaitTimeout = WaitTimeout.Seconds(30);

   readonly IAwaitableMonitor _monitor = IAwaitableMonitor.New();
   readonly HashSet<TimedWait> _timedWaits = [];
   int _timedWaitsBegun;

   ///<summary>How many waits have begun to count on this clock. A call begins one only when it has to wait for an endpoint, and another each time that it was<br/>
   /// sent in vain and has to wait again.</summary>
   internal int TimedWaitsBegun => _monitor.Read(() => _timedWaitsBegun);

   ///<summary>Completes once another wait has begun than the first <paramref name="after"/>, or <paramref name="unlessEnded"/> has completed.</summary>
   internal async Task AwaitTimedWaitAsync(int after, Task unlessEnded)
   {
      _ = unlessEnded.ContinueWith(_ => _monitor.Update(() => {}), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
      if(!await _monitor.TryAwaitAsync(() => _timedWaitsBegun > after || unlessEnded.IsCompleted, waitTimeout: TimedWaitTimeout))
         throw new TimeoutException("The call neither waited for an endpoint nor ended.");
   }

   ///<summary>Completes once a wait counts on this clock that has <paramref name="timeLeft"/> left.</summary>
   internal async Task AwaitTimedWaitAsync(TimeSpan timeLeft)
   {
      if(!await _monitor.TryAwaitAsync(() => _timedWaits.Any(it => it.EndsAt == GetUtcNow() + timeLeft), waitTimeout: TimedWaitTimeout))
         throw new TimeoutException($"No wait with {timeLeft} left began on the Caller's clock.");
   }

   ///<summary>Creates a timer, and observes it as a timed wait's if it is created already set, as a wait's is. The alarm of a call's deadline sets its<br/>
   /// timer only later, and for a minute at most, which could be taken for a wait.</summary>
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

   ///<summary>The timer of a wait, which disposes it as it ends.</summary>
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
