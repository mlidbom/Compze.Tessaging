using System.Diagnostics.CodeAnalysis;
using Compze.Internals.Contracts;

namespace Compze.Tessaging._private.CommitOrder;

sealed class CommitOrderedQueue<TItem>
{
   readonly LinkedList<Position> _positions = [];

   internal int Count { get; private set; }

   internal bool CanDequeue => _positions.First?.Value.HasCommitted == true;

   internal Position EnqueuePending(IReadOnlyList<TItem> items)
   {
      Argument.Assert(items.Count > 0, () => "A queue position requires at least one item.");
      var position = new Position(items);
      position.Node = _positions.AddLast(position);
      Count += items.Count;
      return position;
   }

   internal void Enqueue(IReadOnlyList<TItem> committedItems) => Commit(EnqueuePending(committedItems));

   internal bool Commit(Position position)
   {
      if(position.IsRemoved) return false;
      State.Assert(!position.HasCommitted, () => "This queue position has already committed. A unit of work can commit only once.");
      position.HasCommitted = true;
      return true;
   }

   internal IReadOnlyList<TItem> Withdraw(Position position)
   {
      if(position.IsRemoved) return [];
      State.Assert(!position.HasCommitted, () => "A committed queue position cannot be withdrawn.");
      IReadOnlyList<TItem> withdrawn = [..position.Items];
      Remove(position);
      return withdrawn;
   }

   internal bool TryDequeue([MaybeNullWhen(false)] out TItem item)
   {
      if(!CanDequeue)
      {
         item = default;
         return false;
      }

      var first = _positions.First!.Value;
      item = first.Items.Dequeue();
      Count--;
      if(first.Items.Count == 0) Remove(first);
      return true;
   }

   internal IReadOnlyList<TItem> Clear()
   {
      IReadOnlyList<TItem> items = [.._positions.SelectMany(it => it.Items)];
      foreach(var position in _positions)
      {
         position.IsRemoved = true;
         position.Node = null;
      }
      _positions.Clear();
      Count = 0;
      return items;
   }

   internal IReadOnlyList<TItem> RemoveCommittedItems(Func<TItem, bool> predicate)
   {
      List<TItem> removed = [];
      foreach(var position in _positions.Where(it => it.HasCommitted).ToList())
      {
         List<TItem> retained = [];
         foreach(var item in position.Items) (predicate(item) ? removed : retained).Add(item);
         Count -= position.Items.Count - retained.Count;
         position.Items.Clear();
         retained.ForEach(position.Items.Enqueue);
         if(position.Items.Count == 0) Remove(position);
      }
      return removed;
   }

   void Remove(Position position)
   {
      Count -= position.Items.Count;
      _positions.Remove(position.Node._assert().NotNull());
      position.Node = null;
      position.IsRemoved = true;
   }

   internal sealed class Position
   {
      internal Position(IReadOnlyList<TItem> items) => Items = new Queue<TItem>(items);

      internal Queue<TItem> Items { get; }
      internal LinkedListNode<Position>? Node { get; set; }
      internal bool HasCommitted { get; set; }

      internal bool IsRemoved { get; set; }
   }
}
