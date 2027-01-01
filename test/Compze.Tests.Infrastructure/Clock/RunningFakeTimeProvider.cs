using System.Diagnostics;

namespace Compze.Tests.Infrastructure.Clock;

public sealed class RunningFakeTimeProvider : TimerObservingFakeTimeProvider, IDisposable
{
   readonly PeriodicTimer _ticks = new(TimeSpan.FromMilliseconds(10));

   public RunningFakeTimeProvider() => _ = Task.Run(AdvanceInRealTimeUntilDisposedAsync);

   public void Dispose() => _ticks.Dispose();

   async Task AdvanceInRealTimeUntilDisposedAsync()
   {
      var realTime = Stopwatch.StartNew();
      var previousElapsed = TimeSpan.Zero;
      while(await _ticks.WaitForNextTickAsync().ConfigureAwait(false))
      {
         var elapsed = realTime.Elapsed;
         Advance(elapsed - previousElapsed);
         previousElapsed = elapsed;
      }
   }
}
