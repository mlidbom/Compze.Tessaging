using Compze.Threading;

namespace Compze.Tessaging._private.HandlerAvailability;

partial class HandlerAvailabilityTimeout
{
   internal sealed class Countdown
   {
      readonly TimeSpan _duration;
      readonly TimeProvider _clock;
      readonly long _startedAt;
      TimeSpan _pausedTime = TimeSpan.Zero;
      long? _pausedAt;

      internal Countdown(TimeSpan duration, TimeProvider clock)
      {
         _duration = duration;
         _clock = clock;
         _startedAt = clock.GetTimestamp();
      }

      internal void Pause() => _pausedAt = _clock.GetTimestamp();

      internal void Resume()
      {
         if(_pausedAt is {} pausedAt) _pausedTime += _clock.GetElapsedTime(pausedAt);
         _pausedAt = null;
      }

      internal void CancelPause() => _pausedAt = null;

      internal WaitTimeout Remaining =>
         _duration == Timeout.InfiniteTimeSpan ? WaitTimeout.Infinite
         : UnpausedTime < _duration ? new WaitTimeout(_duration - UnpausedTime)
         : WaitTimeout.Zero;

      TimeSpan UnpausedTime => _clock.GetElapsedTime(_startedAt, _pausedAt ?? _clock.GetTimestamp()) - _pausedTime;
   }
}
