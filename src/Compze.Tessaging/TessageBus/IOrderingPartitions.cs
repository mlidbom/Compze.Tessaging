using Compze.Tessaging.Endpoints.ExactlyOnce;

namespace Compze.Tessaging.TessageBus;

///<summary>Takes ordering partitions offline, and brings them back online. While a partition is offline, the<br/>
/// endpoint receives and stores its tessages, but does not handle them. In the container of an endpoint that<br/>
/// declares <see cref="ExactlyOnceEndpointBuilder.PartitionHandlingOrderBy"/>.</summary>
///<remarks>
/// <para>Use it when the tessages of a partition cannot be handled for a while, and retrying would not help, such<br/>
/// as when the recipient of messages is away. A tessage that causes the application to bring a partition online<br/>
/// must not itself be in that partition, or it will never be handled.</para>
/// <para>The endpoint does not store which partitions are offline: every partition is online when the endpoint<br/>
/// starts. The application must store it, and take those partitions offline in<br/>
/// <see cref="ExactlyOnceEndpointBuilder.OnClaimed"/>.</para>
///</remarks>
public interface IOrderingPartitions
{

   ///<summary>Stops handling the tessages of <paramref name="partition"/> until it is brought online. Does nothing<br/>
   /// if it is offline.</summary>
   ///<remarks>
   /// <para>It takes effect at once, also in a unit of work that then rolls back. In a unit of work, call it after<br/>
   /// the commit.</para>
   /// <para>A handling attempt that is in progress is completed. If it fails, the tessage is held like the others,<br/>
   /// first in their order. The time that a tessage is held does not count toward the endpoint's<br/>
   /// <see cref="RetryPolicy"/>.</para>
   ///</remarks>
   void TakeOffline(OrderingPartitionId partition);

   ///<summary>Handles the tessages of <paramref name="partition"/> again, in the order the endpoint received them.<br/>
   /// Does nothing if it is online.</summary>
   ///<remarks>It takes effect at once, also in a unit of work that then rolls back. The held tessages come behind<br/>
   /// the tessages that the endpoint already has waiting. So a tessage without a partition that was received while<br/>
   /// this one was offline is handled before them.</remarks>
   void BringOnline(OrderingPartitionId partition);
}
