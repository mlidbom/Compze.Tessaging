using Compze.Internals.Contracts;
using Compze.Tessaging.TessageBus._private.AtLeastOnce;

namespace Compze.Tessaging.TessageBus._private.Inbox;

partial class Inbox
{
   partial class HandlerExecutionEngine
   {
      partial class Coordinator
      {
         sealed class ReadyQueue
         {
            internal ReadyQueue(Action<HandlerExecutionTask> onHeldOffline, Action<HandlerExecutionTask> onRequeued)
            {
               _onHeldOffline = onHeldOffline;
               _onRequeued = onRequeued;
            }

            readonly Action<HandlerExecutionTask> _onHeldOffline;
            readonly Action<HandlerExecutionTask> _onRequeued;

            long _nextPosition;

            readonly Dictionary<HandlerExecutionTask, QueueEntry> _waiting = [];
            readonly SortedSet<QueueEntry> _unordered = new(QueueEntry.ByPosition);
            readonly SortedSet<QueueEntry> _endpointWide = new(QueueEntry.ByPosition);
            readonly Dictionary<OrderingPartitionId, SortedSet<QueueEntry>> _partitionQueues = [];

            readonly SortedSet<QueueEntry> _partitionHeads = new(QueueEntry.ByPosition);

            readonly UnblockedPartitionHeads _unblockedPartitionHeads = new();

            readonly HashSet<OrderingPartitionId> _blockedPartitions = [];

            readonly List<QueueEntry> _pendingSelfSends = [];

            readonly HandlingOrderBlockers _handlingOrderBlockers = new();

            readonly Dictionary<OrderingPartitionId, OfflinePartitionQueue> _offlineOrderingPartitions = [];

            internal int Count => _waiting.Count;

            internal bool Contains(TessageId tessageId) => _waiting.Keys.Any(it => it.TessageId == tessageId) || _offlineOrderingPartitions.Values.Any(it => it.Contains(tessageId));

            internal bool IsPartitionOffline(HandlerExecutionTask tessage) =>
               tessage.OrderScope.OrderingPartition is {} partition && _offlineOrderingPartitions.ContainsKey(partition);

            internal void TakeOffline(OrderingPartitionId partition)
            {
               if(!_offlineOrderingPartitions.TryAdd(partition, new OfflinePartitionQueue())) return;
               if(!_partitionQueues.TryGetValue(partition, out var waiting)) return;

               var queuedEntries = waiting.ToList();
               UpdatePartition(partition, waiting.Clear);
               queuedEntries.ForEach(HoldOffline);
            }

            internal void BringOnline(OrderingPartitionId partition)
            {
               if(!_offlineOrderingPartitions.Remove(partition, out var offlineQueue)) return;

               foreach(var tessage in offlineQueue.TessagesInOrder)
               {
                  Enqueue(tessage);
                  _onRequeued(tessage);
               }
            }

            internal void HoldInterruptedTessageOffline(HandlerExecutionTask executing)
            {
               EndExecution(executing);
               _offlineOrderingPartitions[executing.OrderScope.OrderingPartition!.Value].SetInterruptedTessage(executing);
               _onHeldOffline(executing);
            }

            internal void Enqueue(HandlerExecutionTask tessage) => MarkReady(AddEntry(tessage, isPendingSenderCommit: false));

            internal void EnqueuePendingSenderCommit(HandlerExecutionTask tessage) => _pendingSelfSends.Add(AddEntry(tessage, isPendingSenderCommit: true));

            internal void OnSenderCommitted(HandlerExecutionTask tessage)
            {
               _waiting[tessage].OnSenderCommitted();
               ReleaseUnblockedSelfSends();
            }

            internal void Withdraw(HandlerExecutionTask tessage) => RemoveEntry(tessage);

            internal HandlerExecutionTask? FindFirstDispatchable(Func<HandlerExecutionTask, bool> canStartHandling)
            {
               var first = _unordered.FirstOrDefault(it => canStartHandling(it.Tessage));
               return FindEarlierEntry(first, FindFirstDispatchableOrderedEntry(canStartHandling))?.Tessage;

               static QueueEntry? FindEarlierEntry(QueueEntry? one, QueueEntry? other) =>
                  one == null ? other : other == null || one.Position < other.Position ? one : other;
            }

            internal bool IsDispatchBlockedUntilExecutionEnds(Func<HandlerExecutionTask, bool> hasCapacity) =>
               FindFirstDispatchable(hasCapacity) == null
            && _pendingSelfSends.All(it => !hasCapacity(it.Tessage) || _handlingOrderBlockers.Blocks(it.Tessage.OrderScope));

            internal void StartExecution(HandlerExecutionTask dispatchable)
            {
               State.Assert(!_handlingOrderBlockers.Blocks(dispatchable.OrderScope), $"Tessage {dispatchable.TessageId} was dispatched while an earlier ordered tessage blocked it.");
               RemoveEntry(dispatchable);
               _handlingOrderBlockers.Add(dispatchable.OrderScope);
               if(dispatchable.OrderScope.OrderingPartition is {} partition) UpdatePartition(partition, () => State.Assert(_blockedPartitions.Add(partition)));
            }

            internal void EndExecution(HandlerExecutionTask executing)
            {
               _handlingOrderBlockers.Remove(executing.OrderScope);
               if(executing.OrderScope.OrderingPartition is {} partition) UpdatePartition(partition, () => State.Assert(_blockedPartitions.Remove(partition)));
            }

            internal void AssertBlockedOnStop(HandlerExecutionTask executing) =>
               State.Assert(!executing.OrderScope.IsOrdered || _handlingOrderBlockers.Blocks(executing.OrderScope), $"Tessage {executing.TessageId}, left unhandled at shutdown, no longer blocks later ordered tessages.");

            QueueEntry AddEntry(HandlerExecutionTask tessage, bool isPendingSenderCommit)
            {
               var waiting = new QueueEntry(tessage, _nextPosition++, isPendingSenderCommit);
               _waiting.Add(tessage, waiting);
               return waiting;
            }

            void RemoveEntry(HandlerExecutionTask tessage)
            {
               State.Assert(_waiting.Remove(tessage, out var waiting), $"Tessage {tessage.TessageId} was removed from a ready queue that did not contain it.");
               if(_pendingSelfSends.Remove(waiting))
               {
                  ReleaseUnblockedSelfSends();
                  return;
               }

               var scope = waiting.Tessage.OrderScope;
               if(scope.OrderingPartition is {} partition) UpdatePartition(partition, () => State.Assert(_partitionQueues[partition].Remove(waiting)));
               else State.Assert((scope.IsOrdered ? _endpointWide : _unordered).Remove(waiting));
            }

            void MarkReady(QueueEntry waiting)
            {
               var scope = waiting.Tessage.OrderScope;
               if(IsPartitionOffline(waiting.Tessage)) HoldOffline(waiting);
               else if(scope.OrderingPartition is {} partition) UpdatePartition(partition, () => State.Assert(GetOrCreatePartitionQueue(partition).Add(waiting)));
               else State.Assert((scope.IsOrdered ? _endpointWide : _unordered).Add(waiting));
            }

            void HoldOffline(QueueEntry waiting)
            {
               State.Assert(_waiting.Remove(waiting.Tessage), $"Tessage {waiting.Tessage.TessageId} cannot move offline because it is missing from the ready queue.");
               _offlineOrderingPartitions[waiting.Tessage.OrderScope.OrderingPartition!.Value].Add(waiting);
               _onHeldOffline(waiting.Tessage);
            }

            SortedSet<QueueEntry> GetOrCreatePartitionQueue(OrderingPartitionId partition)
            {
               if(!_partitionQueues.TryGetValue(partition, out var waiting)) _partitionQueues.Add(partition, waiting = new SortedSet<QueueEntry>(QueueEntry.ByPosition));
               return waiting;
            }

            void UpdatePartition(OrderingPartitionId partition, Action change)
            {
               if(_partitionQueues.TryGetValue(partition, out var before) && before.Min is {} headBefore)
               {
                  _partitionHeads.Remove(headBefore);
                  _unblockedPartitionHeads.Remove(headBefore);
               }

               change();

               if(!_partitionQueues.TryGetValue(partition, out var after)) return;
               if(after.Min is not {} headAfter)
               {
                  _partitionQueues.Remove(partition);
                  return;
               }

               _partitionHeads.Add(headAfter);
               if(!_blockedPartitions.Contains(partition)) _unblockedPartitionHeads.Add(headAfter);
            }

            QueueEntry? FindFirstDispatchableOrderedEntry(Func<HandlerExecutionTask, bool> canStartHandling)
            {
               var endpointHead = _endpointWide.Min;
               if(endpointHead != null && IsUnblocked(endpointHead) && !IsAhead(_partitionHeads.Min, endpointHead))
                  return canStartHandling(endpointHead.Tessage) ? endpointHead : null;

               return _unblockedPartitionHeads.FindFirstDispatchable(canStartHandling) is {} partitionHead && IsUnblocked(partitionHead) && !IsAhead(endpointHead, partitionHead)
                         ? partitionHead
                         : null;

               static bool IsAhead(QueueEntry? candidate, QueueEntry other) => candidate != null && candidate.Position < other.Position;
            }

            bool IsUnblocked(QueueEntry orderedEntry) => !_handlingOrderBlockers.Blocks(orderedEntry.Tessage.OrderScope);

            void ReleaseUnblockedSelfSends()
            {
               var pendingBlockers = new HandlingOrderBlockers();
               foreach(var waiting in _pendingSelfSends.ToList())
               {
                  if(!waiting.IsPendingSenderCommit && !pendingBlockers.Blocks(waiting.Tessage.OrderScope))
                  {
                     _pendingSelfSends.Remove(waiting);
                     MarkReady(waiting);
                  }
                  else pendingBlockers.Add(waiting.Tessage.OrderScope);
               }
            }

            sealed class OfflinePartitionQueue
            {
               HandlerExecutionTask? _interruptedTessage;
               readonly SortedSet<QueueEntry> _queuedEntries = new(QueueEntry.ByPosition);

               internal IReadOnlyList<HandlerExecutionTask> TessagesInOrder =>
                  [.. _interruptedTessage is {} first ? [first] : Array.Empty<HandlerExecutionTask>(), .. _queuedEntries.Select(it => it.Tessage)];

               internal bool Contains(TessageId tessageId) => _interruptedTessage?.TessageId == tessageId || _queuedEntries.Any(it => it.Tessage.TessageId == tessageId);

               internal void Add(QueueEntry waiting) => State.Assert(_queuedEntries.Add(waiting));

               internal void SetInterruptedTessage(HandlerExecutionTask tessage)
               {
                  State.Assert(_interruptedTessage == null, $"Tessage {tessage.TessageId} cannot be held as the interrupted execution. Tessage {_interruptedTessage?.TessageId} already occupies that position.");
                  _interruptedTessage = tessage;
               }
            }

            sealed class UnblockedPartitionHeads
            {
               readonly SortedSet<QueueEntry> _transactional = new(QueueEntry.ByPosition);
               readonly Dictionary<NonTransactionalTommandRegistration, SortedSet<QueueEntry>> _byNonTransactionalRegistration = [];

               internal void Add(QueueEntry head) => State.Assert(GetOrCreateGroup(head).Add(head));

               internal void Remove(QueueEntry head) => GetOrCreateGroup(head).Remove(head);

               internal QueueEntry? FindFirstDispatchable(Func<HandlerExecutionTask, bool> canStartHandling)
               {
                  var first = FindEligibleHead(_transactional);
                  foreach(var group in _byNonTransactionalRegistration.Values)
                     if(FindEligibleHead(group) is {} head && (first == null || head.Position < first.Position)) first = head;
                  return first;

                  QueueEntry? FindEligibleHead(SortedSet<QueueEntry> group) => group.Min is {} head && canStartHandling(head.Tessage) ? head : null;
               }

               SortedSet<QueueEntry> GetOrCreateGroup(QueueEntry head)
               {
                  if(head.Tessage.NonTransactionalHandler is not {} registration) return _transactional;
                  if(!_byNonTransactionalRegistration.TryGetValue(registration, out var group))
                     _byNonTransactionalRegistration.Add(registration, group = new SortedSet<QueueEntry>(QueueEntry.ByPosition));
                  return group;
               }
            }

            sealed class QueueEntry(HandlerExecutionTask tessage, long position, bool isPendingSenderCommit)
            {
               internal static readonly IComparer<QueueEntry> ByPosition = Comparer<QueueEntry>.Create((left, right) => left.Position.CompareTo(right.Position));

               internal HandlerExecutionTask Tessage { get; } = tessage;
               internal long Position { get; } = position;

               internal bool IsPendingSenderCommit { get; private set; } = isPendingSenderCommit;

               internal void OnSenderCommitted()
               {
                  State.Assert(IsPendingSenderCommit);
                  IsPendingSenderCommit = false;
               }
            }
         }
      }
   }
}
