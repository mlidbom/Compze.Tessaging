using Compze.Threading;
using Microsoft.Extensions.Time.Testing;

namespace Compze.Tests.Infrastructure.Clock;

public sealed class TimerRacingFakeTimeProvider(DateTimeOffset start) : FakeTimeProvider(start)
{
   readonly IMonitor _monitor = IMonitor.New();
   readonly List<Race> _races = [];

   public Task AdvanceBeforeTimerStartsAsync(TimeSpan dueTime, params TimeSpan[] steps) => AddRace(new Race(dueTime, advanceAfterTimerStarts: false, steps));

   public Task AdvanceAfterTimerStartsAsync(TimeSpan dueTime, TimeSpan step) => AddRace(new Race(dueTime, advanceAfterTimerStarts: true, [step]));

   Task AddRace(Race race)
   {
      _monitor.Locked(() => _races.Add(race));
      return race.Started;
   }

   Race? FindAndRemoveRace(TimeSpan dueTime) => _monitor.Locked(() =>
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

   sealed class Race(TimeSpan dueTime, bool advanceAfterTimerStarts, IEnumerable<TimeSpan> steps)
   {
      readonly bool _advanceAfterTimerStarts = advanceAfterTimerStarts;
      readonly Queue<TimeSpan> _steps = new(steps);
      readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

      internal TimeSpan DueTime { get; } = dueTime;
      internal Task Started => _started.Task;

      internal bool SetTimer(FakeTimeProvider clock, Func<bool> setTimer)
      {
         if(!_advanceAfterTimerStarts) AdvanceNextStep();
         var set = setTimer();
         if(_advanceAfterTimerStarts) AdvanceNextStep();
         return set;

         void AdvanceNextStep()
         {
            if(!_steps.TryDequeue(out var step)) return;
            clock.Advance(step);
            _started.TrySetResult();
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
         _race ??= _clock.FindAndRemoveRace(dueTime);
         return _race?.SetTimer(_clock, SetTimer) ?? SetTimer();

         bool SetTimer() => _timer.Change(dueTime, period);
      }

      public void Dispose() => _timer.Dispose();
      public ValueTask DisposeAsync() => _timer.DisposeAsync();
   }
}
