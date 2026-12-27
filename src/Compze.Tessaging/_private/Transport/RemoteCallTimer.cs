using Compze.Tessaging._private.Clocks;
using Compze.Threading;

namespace Compze.Tessaging._private.Transport;

sealed class RemoteCallTimer : IDisposable
{
   readonly IMonitor _monitor = IMonitor.New();
   readonly AlarmClock.Alarm _alarm;
   readonly Action _expire;
   bool _disposed;

   internal static IDisposable Schedule(RemoteCallBudget budget, Action expire) =>
      budget.Clock == TimeProvider.System
         ? DedicatedThreadTimer.Schedule(budget.Remaining, expire)
         : new RemoteCallTimer(budget, expire);

   RemoteCallTimer(RemoteCallBudget budget, Action expire)
   {
      _expire = expire;
      _alarm = new AlarmClock(budget.Clock).CreateAlarm(Expire);
      _alarm.Set(() => budget.Remaining);
   }

   void Expire() => _monitor.Locked(() =>
   {
      if(!_disposed) _expire();
   });

   public void Dispose()
   {
      _monitor.Locked(() => { _disposed = true; });
      _alarm.Dispose();
   }
}
