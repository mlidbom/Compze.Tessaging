using Compze.Tessaging._private.Clocks;

namespace Compze.Tessaging.TessageBus._private.Inbox;

partial class Inbox
{
   partial class HandlerExecutionEngine
   {
      partial class Coordinator
      {
         sealed class DelayedWorkQueue(InboxClock clock) : IDisposable
         {
            readonly InboxClock _clock = clock;
            readonly PriorityQueue<HandlerExecutionTask, DateTime> _waiting = new();
            AlarmClock.Alarm? _alarm;

            internal void Start(Action wakeForDueWork)
            {
               _alarm = _clock.CreateAlarm(wakeForDueWork);
               ScheduleNextWakeup();
            }

            internal bool TryPostpone(HandlerExecutionTask work)
            {
               if(work.EarliestHandlingTimeUtc is not {} earliest || earliest <= _clock.UtcNow) return false;

               _waiting.Enqueue(work, earliest);
               if(_waiting.Peek() == work) ScheduleNextWakeup();
               return true;
            }

            internal void ReleaseDueWork(Action<HandlerExecutionTask> enqueueReady)
            {
               while(_waiting.TryPeek(out _, out var earliest) && _clock.HasReached(earliest))
                  enqueueReady(_waiting.Dequeue());
               ScheduleNextWakeup();
            }

            void ScheduleNextWakeup()
            {
               if(_alarm == null) return;
               if(_waiting.TryPeek(out _, out var earliest)) _alarm.Set(() => earliest - _clock.UtcNow);
               else _alarm.Cancel();
            }

            public void Dispose() => _alarm?.Dispose();
         }
      }
   }
}
