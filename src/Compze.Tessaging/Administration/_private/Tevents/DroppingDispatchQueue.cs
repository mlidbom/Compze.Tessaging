using System.Transactions;
using Compze.Internals.Contracts;
using Compze.Threading.Tasks;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Threading;
using Compze.Threading.ResourceAccess;

namespace Compze.Tessaging.Administration._private.Tevents;

sealed class DroppingDispatchQueue<TItem>
{
   readonly string _pumpTaskName;
   readonly int _capacity;
   readonly Func<TItem, DateTime, Task> _dispatch;
   readonly Func<DateTime, Task> _onItemsDropped;
   readonly IBackgroundExceptionReporter _backgroundExceptionReporter;
   readonly ITaskRunner _taskRunner;
   readonly IAwaitableThreadShared<QueueState> _state = IAwaitableThreadShared.New(new QueueState());

   internal DroppingDispatchQueue(string pumpTaskName, int capacity, Func<TItem, DateTime, Task> dispatch, Func<DateTime, Task> onItemsDropped, IBackgroundExceptionReporter backgroundExceptionReporter, ITaskRunner taskRunner)
   {
      _pumpTaskName = pumpTaskName;
      _capacity = capacity;
      _dispatch = dispatch;
      _onItemsDropped = onItemsDropped;
      _backgroundExceptionReporter = backgroundExceptionReporter;
      _taskRunner = taskRunner;
   }

   internal bool TryEnqueue(TItem item, DateTime occurredUtc)
   {
      var outcome = _state.Update(it => it.TryEnqueue(item, occurredUtc, _capacity));
      if(outcome == EnqueueOutcome.QueuedWithPumpStartRequired) StartPumpWithoutExecutionContext();
      return outcome != EnqueueOutcome.Dropped;
   }

   internal async Task EnqueueWhenCapacityAvailableAsync(TItem item, DateTime occurredUtc, CancellationToken cancellationToken)
   {
      var outcome = await _state.UpdateWhenAsync(it => it.HasRoom(_capacity), it => it.Enqueue(item, occurredUtc), cancellationToken).caf();
      if(outcome == EnqueueOutcome.QueuedWithPumpStartRequired) StartPumpWithoutExecutionContext();
   }

   internal async Task AwaitDrainedAsync(WaitTimeout timeout) => await _state.AwaitAsync(it => !it.IsPumping, timeout: timeout).caf();

   void StartPumpWithoutExecutionContext() => _ = ExecutionContext.RunWithFlowSuppressedAsync(() => _taskRunner.RunAsync(_pumpTaskName, PumpUntilEmptyAsync));

   async Task PumpUntilEmptyAsync()
   {
      State.Assert(Transaction.Current == null, $"The pump of {_pumpTaskName} is started with {nameof(ExecutionContext)} flow suppressed, yet an ambient transaction is present.");
      while(_state.Update(it => it.TakeNext(_dispatch, _onItemsDropped)) is {} next)
      {
         try
         {
            await next().caf();
         }
#pragma warning disable CA1031 //What a call throws is reported, and must never stop the pump from making the calls after it.
         catch(Exception exception)
#pragma warning restore CA1031
         {
            _backgroundExceptionReporter.ReportException(exception);
         }
      }
   }

   enum EnqueueOutcome
   {
      Queued,
      QueuedWithPumpStartRequired,
      Dropped
   }

   class QueueState
   {
      readonly Queue<(TItem Item, DateTime OccurredUtc)> _pending = new();
      DateTime? _earliestDroppedUtc;

      internal bool IsPumping { get; private set; }

      internal bool HasRoom(int capacity) => _pending.Count < capacity;

      internal EnqueueOutcome TryEnqueue(TItem item, DateTime occurredUtc, int capacity)
      {
         if(HasRoom(capacity)) return Enqueue(item, occurredUtc);

         //A full queue has its pump running, which reports the drop before it takes the next item.
         if(_earliestDroppedUtc == null || occurredUtc < _earliestDroppedUtc) _earliestDroppedUtc = occurredUtc;
         return EnqueueOutcome.Dropped;
      }

      internal EnqueueOutcome Enqueue(TItem item, DateTime occurredUtc)
      {
         _pending.Enqueue((item, occurredUtc));
         if(IsPumping) return EnqueueOutcome.Queued;
         IsPumping = true;
         return EnqueueOutcome.QueuedWithPumpStartRequired;
      }

      internal Func<Task>? TakeNext(Func<TItem, DateTime, Task> dispatch, Func<DateTime, Task> onItemsDropped)
      {
         if(_earliestDroppedUtc is {} earliestDroppedUtc)
         {
            _earliestDroppedUtc = null;
            return () => onItemsDropped(earliestDroppedUtc);
         }

         if(_pending.Count > 0)
         {
            var next = _pending.Dequeue();
            return () => dispatch(next.Item, next.OccurredUtc);
         }

         IsPumping = false;
         return null;
      }
   }
}
