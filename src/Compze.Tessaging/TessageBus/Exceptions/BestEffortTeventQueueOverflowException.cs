using Compze.Tessaging.TessageBus._private.BestEffortDelivery;
using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging.TessageBus.Exceptions;

///<summary>Thrown when a best-effort tevent is published and 10,000 tevents are already queued for one of its<br/>
/// receivers. The publish fails, so no tevent is lost without notice.</summary>
///<remarks>The queue grows while a known subscriber is disconnected or cannot keep up, and while a required<br/>
/// endpoint has not been discovered. To avoid the queue, see <see cref="EndpointBuilder.DoNotQueueTeventsFor"/>.</remarks>
public class BestEffortTeventQueueOverflowException : Exception
{
   internal BestEffortTeventQueueOverflowException(EndpointId peerId) : base(
      $"Cannot queue another best-effort tevent for peer {peerId}, because its queue has reached the maximum of {BestEffortTeventQueues.MaximumQueuedTeventsPerPeer} tevents, including those reserved by uncommitted transactions. " +
      "The peer has been down, or has received tevents too slowly, for too long. The publish fails, so that no tevent is lost without an error.") {}
}
