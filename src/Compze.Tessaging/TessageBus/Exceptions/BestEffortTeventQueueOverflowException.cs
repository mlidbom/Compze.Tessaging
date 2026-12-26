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
      $"Cannot queue another best-effort tevent for peer {peerId}: its queue is at the bound of {BestEffortTeventQueues.MaximumQueuedTeventsPerPeer} tevents (queued, plus reserved by uncommitted transactions). " +
      "The peer has been down, or unable to keep up, for long enough to exhaust the bound. The publish fails rather than tevents being silently shed.") {}
}
