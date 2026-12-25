namespace Compze.Tessaging.TessageBus._private.Inbox;

sealed class OrderingPartitions : IOrderingPartitions
{
   readonly Inbox.HandlerExecutionEngine _handling;

   internal OrderingPartitions(Inbox.HandlerExecutionEngine handling) => _handling = handling;

   public void TakeOffline(OrderingPartitionId partition) => _handling.TakeOffline(partition);

   public void BringOnline(OrderingPartitionId partition) => _handling.BringOnline(partition);
}
