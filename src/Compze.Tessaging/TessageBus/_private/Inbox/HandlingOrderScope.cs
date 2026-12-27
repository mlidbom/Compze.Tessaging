namespace Compze.Tessaging.TessageBus._private.Inbox;

sealed class HandlingOrderScope
{
   internal static readonly HandlingOrderScope Unordered = new(isOrdered: false, orderingPartition: null);
   internal static readonly HandlingOrderScope EndpointWide = new(isOrdered: true, orderingPartition: null);

   internal static HandlingOrderScope ForPartition(OrderingPartitionId partition) => new(isOrdered: true, partition);

   HandlingOrderScope(bool isOrdered, OrderingPartitionId? orderingPartition)
   {
      IsOrdered = isOrdered;
      OrderingPartition = orderingPartition;
   }

   internal bool IsOrdered { get; }

   internal OrderingPartitionId? OrderingPartition { get; }

   internal bool IsEndpointWide => IsOrdered && OrderingPartition == null;

   internal bool RequiresOrderingWith(HandlingOrderScope other) =>
      IsOrdered && other.IsOrdered && (IsEndpointWide || other.IsEndpointWide || OrderingPartition.Equals(other.OrderingPartition));
}
