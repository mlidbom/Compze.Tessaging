using Compze.Threading.ResourceAccess;
using Compze.Threading.Testing;

namespace Compze.Tests.Infrastructure.Clock;

///<summary>Lets a fact block the code that sets a timer, at the point where it has just set it.</summary>
public sealed class TimerGatingFakeTimeProvider : TimerObservingFakeTimeProvider
{
   readonly IThreadShared<Dictionary<TimeSpan, IThreadGate>> _gates = IThreadShared.New(new Dictionary<TimeSpan, IThreadGate>());

   ///<summary>From now on, each thread that creates a timer with this due time passes through <paramref name="gate"/> once the timer is set.</summary>
   public void GateTimers(TimeSpan dueTime, IThreadGate gate) => _gates.Locked(it => it.Add(dueTime, gate));

   public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
   {
      var timer = base.CreateTimer(callback, state, dueTime, period);
      _gates.Locked(it => it.GetValueOrDefault(dueTime))?.AwaitPassThrough();
      return timer;
   }
}
