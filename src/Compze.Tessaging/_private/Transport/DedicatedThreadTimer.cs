using System.Diagnostics;
using Compze.Internals.Logging;
using Compze.Threading;

namespace Compze.Tessaging._private.Transport;

sealed class DedicatedThreadTimer
{
   static readonly DedicatedThreadTimer Shared = new();

   static readonly TimeSpan LongestDelay = TimeSpan.FromDays(365);

   static readonly TimeSpan LongestWait = TimeSpan.FromHours(1);

   readonly IAwaitableMonitor _monitor = IAwaitableMonitor.New();
   readonly SortedSet<ScheduledCallback> _waiting = new(ScheduledCallback.DueTimeComparer);
   Thread? _thread;
   long _lastSequenceNumber;
   ScheduledCallback? _running;

   DedicatedThreadTimer() {}

   ///<returns>Disposing it cancels the callback, or waits for the callback to finish if it is already running.</returns>
   internal static IDisposable Schedule(TimeSpan delay, Action callback) => Shared.Add(delay, callback);

   ScheduledCallback Add(TimeSpan delay, Action callback) => _monitor.Update(() =>
   {
      var scheduledCallback = new ScheduledCallback(this, GetDueTimestamp(delay), ++_lastSequenceNumber, callback);
      _waiting.Add(scheduledCallback);
      _thread ??= StartTimerThread();
      return scheduledCallback;
   });

   static long GetDueTimestamp(TimeSpan delay)
   {
      var clamped = delay < TimeSpan.Zero ? TimeSpan.Zero : delay > LongestDelay ? LongestDelay : delay;
      return Stopwatch.GetTimestamp() + (long)(clamped.TotalSeconds * Stopwatch.Frequency);
   }

   Thread StartTimerThread()
   {
      var thread = new Thread(RunDueCallbacks) { IsBackground = true, Name = $"Compze.Tessaging {nameof(DedicatedThreadTimer)}" };
      thread.Start();
      return thread;
   }

   void RunDueCallbacks()
   {
      while(true)
      {
         var due = WaitForNextDueCallback();
         if(due == null) continue;
         due.Run();
         _monitor.Update(() => { _running = null; });
      }
   }

   ScheduledCallback? WaitForNextDueCallback()
   {
      var earliest = _monitor.Read(() => _waiting.Min);
      var wait = earliest == null ? LongestWait : earliest.TimeUntilDue < LongestWait ? earliest.TimeUntilDue : LongestWait;
      ScheduledCallback? taken = null;
      _monitor.TryUpdateWhen(() => _waiting.Min != earliest || earliest is { IsDue: true }, () =>
      {
         if(_waiting.Min is not { IsDue: true } first) return;
         _waiting.Remove(first);
         _running = taken = first;
      }, waitTimeout: new WaitTimeout(wait));
      return taken;
   }

   void Cancel(ScheduledCallback scheduledCallback) =>
      _monitor.UpdateWhen(() => _running != scheduledCallback || Thread.CurrentThread == _thread, () => { _waiting.Remove(scheduledCallback); });

   sealed class ScheduledCallback(DedicatedThreadTimer timer, long dueTimestamp, long sequenceNumber, Action callback) : IDisposable
   {
      internal static readonly IComparer<ScheduledCallback> DueTimeComparer =
         Comparer<ScheduledCallback>.Create((left, right) => left._dueTimestamp != right._dueTimestamp
                                                         ? left._dueTimestamp.CompareTo(right._dueTimestamp)
                                                         : left._sequenceNumber.CompareTo(right._sequenceNumber));

      readonly DedicatedThreadTimer _timer = timer;
      readonly long _dueTimestamp = dueTimestamp;
      readonly long _sequenceNumber = sequenceNumber;
      readonly Action _callback = callback;

      internal bool IsDue => Stopwatch.GetTimestamp() >= _dueTimestamp;

      internal TimeSpan TimeUntilDue => IsDue ? TimeSpan.Zero : Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), _dueTimestamp);

#pragma warning disable CA1031 // Every callback of the process runs on this one thread: one that fails must not stop the others, and nothing else waits for its result.
      internal void Run()
      {
         try { _callback(); }
         catch(Exception failure) { this.Log().Error(failure, "A callback of the dedicated timer thread failed."); }
      }
#pragma warning restore CA1031

      public void Dispose() => _timer.Cancel(this);
   }
}
