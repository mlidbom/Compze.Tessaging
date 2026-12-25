using Compze.Internals.Contracts;

namespace Compze.Tessaging.TessageBus._private.Inbox;

sealed class HandlingOrderBlockers
{
   readonly Dictionary<OrderingPartitionId, int> _countsByPartition = [];
   int _endpointWideCount;

   internal bool Blocks(HandlingOrderScope scope)
   {
      if(!scope.IsOrdered) return false;
      if(_endpointWideCount > 0) return true;
      return scope.OrderingPartition is {} partition ? _countsByPartition.ContainsKey(partition) : _countsByPartition.Count > 0;
   }

   internal void Add(HandlingOrderScope scope)
   {
      if(!scope.IsOrdered) return;
      if(scope.OrderingPartition is {} partition) _countsByPartition[partition] = _countsByPartition.GetValueOrDefault(partition) + 1;
      else _endpointWideCount++;
   }

   internal void Remove(HandlingOrderScope scope)
   {
      if(!scope.IsOrdered) return;
      if(scope.OrderingPartition is {} partition)
      {
         State.Assert(_countsByPartition.TryGetValue(partition, out var count), $"Ordering partition {partition} has no blocker to remove.");
         if(count == 1) _countsByPartition.Remove(partition);
         else _countsByPartition[partition] = count - 1;
         return;
      }

      State.Assert(_endpointWideCount > 0, () => "No endpoint-wide blocker to remove.");
      _endpointWideCount--;
   }
}
