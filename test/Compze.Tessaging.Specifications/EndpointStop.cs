using Compze.Must;
using Compze.Tessaging.Endpoints;
using static Compze.Must.MustActions;

namespace Compze.Tessaging.Specifications;

static class EndpointStop
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(30);

   internal static async Task<Exception> GetInterruptedWaitFailureAsync(Task interruptedWait)
   {
      await interruptedWait.WaitAsync(TestTimeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
      interruptedWait.IsCompleted.Must().BeTrue();
      return (await InvokingAsync(() => interruptedWait).Must().ThrowAsync<Exception>()).Which;
   }

   internal static async Task AwaitDiscoveryStoppedAsync(Endpoint endpoint)
   {
      using var timeout = new CancellationTokenSource(TestTimeout);
      while(endpoint.Address != null) await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);
   }
}
