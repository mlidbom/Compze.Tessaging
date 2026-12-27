using Compze.Threading;

namespace Compze.Tessaging._private.Clocks;

partial class AlarmClock
{
   internal sealed class Alarm : IDisposable
   {
      static readonly TimeSpan MaxTimerInterval = TimeSpan.FromMinutes(1);

      static readonly Type SystemTimerType = GetSystemTimerType();

      readonly AlarmClock _clock;
      readonly Action _onRing;
      readonly ITimer _timer;
      readonly IMonitor _monitor = IMonitor.New();
      Func<TimeSpan>? _getTimeLeft;
      bool _isDisposed;

      internal Alarm(AlarmClock clock, Action onRing)
      {
         _clock = clock;
         _onRing = onRing;
         _timer = clock.TimeProvider.CreateTimer(_ => OnTimerElapsed(), state: null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
      }

      internal void Set(Func<TimeSpan> getTimeLeft) => _monitor.Locked(() =>
      {
         if(_isDisposed) return;
         _getTimeLeft = getTimeLeft;
         SetTimer(getTimeLeft);
      });

      internal void Cancel() => _monitor.Locked(() =>
      {
         if(_getTimeLeft == null) return;
         _getTimeLeft = null;
         _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
      });

      public void Dispose()
      {
         _monitor.Locked(() =>
         {
            _isDisposed = true;
            _getTimeLeft = null;
         });
         _timer.Dispose();
      }

      void SetTimer(Func<TimeSpan> getTimeLeft)
      {
         var isSet = _clock.Call(_ => _timer.GetType() == SystemTimerType ? TrySetSystemTimer(getTimeLeft) : TrySetAdvanceableTimer(getTimeLeft));
         if(!isSet) RingOnThreadPoolIfDue();
      }

      bool TrySetSystemTimer(Func<TimeSpan> getTimeLeft)
      {
         var timeLeft = getTimeLeft();
         if(timeLeft <= TimeSpan.Zero) return false;
         StartTimer(TimeSpan.FromMilliseconds(Math.Ceiling(Min(timeLeft, MaxTimerInterval).TotalMilliseconds)));
         return true;
      }

      bool TrySetAdvanceableTimer(Func<TimeSpan> getTimeLeft)
      {
         var timeLeft = getTimeLeft();
         var interval = timeLeft;
         while(timeLeft > TimeSpan.Zero)
         {
            interval = Min(interval, MaxTimerInterval);
            StartTimer(interval);
            timeLeft = getTimeLeft();
            if(timeLeft >= interval) return true;
            interval = HalveAndRoundUp(timeLeft);
         }
         return false;

         //Rounds up to a whole tick, so that the result is never zero. With zero, the timer would elapse at once.
         static TimeSpan HalveAndRoundUp(TimeSpan time) => TimeSpan.FromTicks((time.Ticks + 1) / 2);
      }

      void StartTimer(TimeSpan interval) => _timer.Change(interval, Timeout.InfiniteTimeSpan);

      static TimeSpan Min(TimeSpan first, TimeSpan second) => first < second ? first : second;

      static Type GetSystemTimerType()
      {
         using var timer = TimeProvider.System.CreateTimer(_ => {}, state: null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
         return timer.GetType();
      }

      void OnTimerElapsed()
      {
         if(IsCalledByCurrentThread) RingOnThreadPoolIfDue();
         else RingIfDue();
      }

      void RingOnThreadPoolIfDue() => ThreadPool.UnsafeQueueUserWorkItem(static it => it.RingIfDue(), this, preferLocal: false);

      void RingIfDue()
      {
         if(_monitor.Locked(TryStartRing)) _onRing();

         bool TryStartRing()
         {
            if(_getTimeLeft is not {} getTimeLeft) return false;
            if(_clock.Call(_ => getTimeLeft()) > TimeSpan.Zero)
            {
               SetTimer(getTimeLeft);
               return false;
            }

            _getTimeLeft = null;
            return true;
         }
      }
   }
}
