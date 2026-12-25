using Compze.Must;
using Compze.Tessaging.Endpoints;
using static Compze.Must.MustActions;

namespace Compze.Tessaging.Specifications;

static class StopEndedWait
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(30);

   internal static async Task<Exception> GetFailureAsync(Task wait)
   {
      await wait.WaitAsync(TestTimeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
      wait.IsCompleted.Must().BeTrue();
      return (await InvokingAsync(() => wait).Must().ThrowAsync<Exception>()).Which;
   }

   internal static async Task AwaitDiscoveryEndedAsync(Endpoint endpoint)
   {
      using var timeout = new CancellationTokenSource(TestTimeout);
      while(endpoint.Address != null) await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);
   }
}
