using Compze.Threading.Tasks;

namespace Compze.Tessaging._private.Clocks;

partial class AlarmClock(TimeProvider timeProvider)
{
   [ThreadStatic] static int _callDepth;

   internal TimeProvider TimeProvider { get; } = timeProvider;

   internal DateTime UtcNow => Call(static it => it.TimeProvider.GetUtcNow().UtcDateTime);

   internal long Timestamp() => Call(static it => it.TimeProvider.GetTimestamp());

   internal TimeSpan ElapsedSince(long timestamp) => TimeProvider.GetElapsedTime(timestamp, Timestamp());

   internal Alarm CreateAlarm(Action onRing) => new(this, onRing);

   internal async Task DelayAsync(Func<TimeSpan> getTimeLeft, CancellationToken cancellationToken)
   {
      var elapsed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      using var alarm = CreateAlarm(elapsed.SetResult);
      alarm.Set(getTimeLeft);
      await elapsed.Task.WaitAsync(cancellationToken).caf();
   }

   static bool IsCalledByCurrentThread => _callDepth > 0;

   TResult Call<TResult>(Func<AlarmClock, TResult> call)
   {
      _callDepth++;
      try { return call(this); }
      finally { _callDepth--; }
   }
}
