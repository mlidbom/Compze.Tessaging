using Compze.Threading.Tasks;

namespace Compze.Tests.Infrastructure;

public static class SpecificationTaskBX
{
   extension(Task @this)
   {
      public async Task<bool> TryAwaitCompletionWithinAsync(TimeSpan timeout)
      {
         await @this.WaitAsync(timeout).caf(ConfigureAwaitOptions.SuppressThrowing);
         return @this.IsCompleted;
      }

      public async Task AwaitCompletionWithinAsync(TimeSpan timeout)
      {
         if(!await @this.TryAwaitCompletionWithinAsync(timeout).caf()) throw new TimeoutException($"The task did not complete within {timeout}.");
      }
   }
}
