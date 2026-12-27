using Compze.Tessaging.Endpoints.ExactlyOnce;

namespace Compze.Tessaging.TessageBus;

///<summary>Whether an exactly-once endpoint handles the tessages of a handler in the order it received them.</summary>
///<remarks>It applies to the exactly-once tessages that the endpoint receives from other endpoints, and to the<br/>
/// tommands of deferred handlers (<see cref="IDeferredTommandHandlerRegistrar"/>). It does not apply to a handler<br/>
/// that runs in the unit of work of the publisher or the sender.</remarks>
public enum HandlingOrder
{
   ///<summary>The default. The endpoint handles its ordered tessages one at a time, in the order it received them.<br/>
   /// A tessage that keeps failing blocks those behind it, until the endpoint's <see cref="RetryPolicy"/> gives up<br/>
   /// and the tessage is marked failed.</summary>
   ///<remarks>An endpoint with an ordering partitioner preserves the order within each partition instead. See<br/>
   /// <see cref="ExactlyOnceEndpointBuilder.PartitionHandlingOrderBy"/>.</remarks>
   Ordered,

   ///<summary>The endpoint handles the tessages as soon as it can, at the same time as others, up to 20 tessages<br/>
   /// at once. A tessage that keeps failing blocks no other. Access to memory that the handler shares with other<br/>
   /// handlers must be synchronized. A tevent is unordered only if all the handlers it runs are.</summary>
   Unordered
}
