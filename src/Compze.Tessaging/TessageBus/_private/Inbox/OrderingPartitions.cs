namespace Compze.Tessaging.TessageBus._private.Inbox;

sealed class OrderingPartitions : IOrderingPartitions
{
   readonly Inbox.HandlerExecutionEngine _handlerExecutionEngine;

   internal OrderingPartitions(Inbox.HandlerExecutionEngine handlerExecutionEngine) => _handlerExecutionEngine = handlerExecutionEngine;

   public void TakeOffline(OrderingPartitionId partition) => _handlerExecutionEngine.TakeOffline(partition);

   public void BringOnline(OrderingPartitionId partition) => _handlerExecutionEngine.BringOnline(partition);
}
