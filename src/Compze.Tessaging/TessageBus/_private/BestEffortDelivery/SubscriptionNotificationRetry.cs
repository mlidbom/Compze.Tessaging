using Compze.Threading.Tasks;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus._private.BestEffortDelivery;

sealed class SubscriptionNotificationRetry(TimeProvider clock)
{
   readonly TimeProvider _clock = clock;

   internal Task DelayAsync(int failures, CancellationToken stopping) =>
      Task.Delay(TimeSpan.FromMilliseconds(100 << Math.Min(failures, 6)), _clock, stopping);

   internal async Task<bool> TryExchangeAsync(IEndpointInformationQueryTransport transport, EndpointConnection connection, ITuery<SubscriptionAcknowledgement> request, CancellationToken stopping)
   {
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5), _clock);
      using var attempt = CancellationTokenSource.CreateLinkedTokenSource(stopping, timeout.Token);
      try { return (await transport.GetAsync(request, connection.Destination, attempt.Token).caf()).Accepted; }
      catch(OperationCanceledException) when(!stopping.IsCancellationRequested && attempt.IsCancellationRequested) { return false; }
      catch(PeerExchangeFailedException failure)
      {
         connection.OnRequestFailed(failure);
         return false;
      }
   }
}
