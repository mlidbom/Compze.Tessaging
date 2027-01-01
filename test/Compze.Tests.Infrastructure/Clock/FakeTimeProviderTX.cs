using System.Diagnostics;
using Microsoft.Extensions.Time.Testing;

namespace Compze.Tests.Infrastructure.Clock;

public static class FakeTimeProviderTX
{
   extension(FakeTimeProvider @this)
   {
      public async Task AdvanceUntilCompletedAsync(Task task, TimeSpan step)
      {
         var realTime = Stopwatch.StartNew();
         while(!task.IsCompleted)
         {
            if(realTime.Elapsed > TimeSpan.FromMinutes(1)) throw new TimeoutException($"The task had not completed a minute after the clock began to be advanced {step} at a time.");
            @this.Advance(step);
            await task.WaitAsync(TimeSpan.FromMilliseconds(100)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing); //Waits for a tenth of a second, or until the task has completed, whether it succeeded or not.
         }

         await task.ConfigureAwait(false);
      }
   }
}
