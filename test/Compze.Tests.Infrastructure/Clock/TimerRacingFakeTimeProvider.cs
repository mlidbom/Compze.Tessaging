using Compze.Threading;
using Microsoft.Extensions.Time.Testing;

namespace Compze.Tests.Infrastructure.Clock;

public sealed class TimerRacingFakeTimeProvider(DateTimeOffset start) : FakeTimeProvider(start)
{
   readonly IMonitor _monitor = IMonitor.New();
   readonly List<Race> _races = [];

   public Task AdvanceBeforeTimerCounts(TimeSpan dueTime, params TimeSpan[] steps) => AddRace(new Race(dueTime, afterTimerCounts: false, steps));

   public Task AdvanceOnceTimerCounts(TimeSpan dueTime, TimeSpan step) => AddRace(new Race(dueTime, afterTimerCounts: true, [step]));

   Task AddRace(Race race)
   {
      _monitor.Locked(() => _races.Add(race));
      return race.Begun;
   }

   Race? TakeRace(TimeSpan dueTime) => _monitor.Locked(() =>
   {
      var race = _races.Find(it => it.DueTime == dueTime);
      if(race != null) _races.Remove(race);
      return race;
   });

   public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
   {
      var timer = new RacedTimer(this, base.CreateTimer(callback, state, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan));
      timer.Change(dueTime, period);
      return timer;
   }

   sealed class Race(TimeSpan dueTime, bool afterTimerCounts, IEnumerable<TimeSpan> steps)
   {
      readonly bool _afterTimerCounts = afterTimerCounts;
      readonly Queue<TimeSpan> _steps = new(steps);
      readonly TaskCompletionSource _begun = new(TaskCreationOptions.RunContinuationsAsynchronously);

      internal TimeSpan DueTime { get; } = dueTime;
      internal Task Begun => _begun.Task;

      internal bool SetTimer(FakeTimeProvider clock, Func<bool> setTimer)
      {
         if(!_afterTimerCounts) TakeStep();
         var set = setTimer();
         if(_afterTimerCounts) TakeStep();
         return set;

         void TakeStep()
         {
            if(!_steps.TryDequeue(out var step)) return;
            clock.Advance(step);
            _begun.TrySetResult();
         }
      }
   }

   sealed class RacedTimer(TimerRacingFakeTimeProvider clock, ITimer timer) : ITimer
   {
      readonly TimerRacingFakeTimeProvider _clock = clock;
      readonly ITimer _timer = timer;
      Race? _race;

      public bool Change(TimeSpan dueTime, TimeSpan period)
      {
         if(dueTime == Timeout.InfiniteTimeSpan) return _timer.Change(dueTime, period);
         _race ??= _clock.TakeRace(dueTime);
         return _race?.SetTimer(_clock, SetTimer) ?? SetTimer();

         bool SetTimer() => _timer.Change(dueTime, period);
      }

      public void Dispose() => _timer.Dispose();
      public ValueTask DisposeAsync() => _timer.DisposeAsync();
   }
}
