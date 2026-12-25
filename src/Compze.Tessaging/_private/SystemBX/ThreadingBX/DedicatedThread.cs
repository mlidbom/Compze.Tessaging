using System.Runtime.CompilerServices;
using Compze.Internals.Contracts;
using Compze.Threading;

namespace Compze.Tessaging._private.SystemBX.ThreadingBX;

sealed class DedicatedThread : IDisposable
{
   readonly IAwaitableMonitor _monitor = IAwaitableMonitor.New();
   readonly Queue<Action> _continuations = [];
   bool _disposed;
   readonly Thread _thread;

   internal DedicatedThread(string name)
   {
      _thread = new Thread(RunContinuations) { IsBackground = true, Name = name };
      _thread.UnsafeStart();
   }

   void RunContinuations()
   {
      while(AwaitNextContinuation() is {} continuation) continuation();
   }

   Action? AwaitNextContinuation() => _monitor.UpdateWhen(() => _continuations.Count > 0 || _disposed, () => _continuations.TryDequeue(out var continuation) ? continuation : null);

   void Enqueue(Action continuation) => _monitor.Update(() =>
   {
      State.NotDisposed(_disposed, this);
      _continuations.Enqueue(continuation);
   });

   internal SwitchAwaitable SwitchToThread() => new(this);

   public void Dispose() => _monitor.Update(() => { _disposed = true; });

   internal readonly struct SwitchAwaitable : ICriticalNotifyCompletion
   {
      readonly DedicatedThread _thread;
      internal SwitchAwaitable(DedicatedThread thread) => _thread = thread;

      public SwitchAwaitable GetAwaiter() => this;
      public bool IsCompleted => Thread.CurrentThread == _thread._thread;
      public void GetResult() {}

      //The compiler and the runtime flow the execution context of an async method themselves.
      public void OnCompleted(Action continuation) => _thread.Enqueue(continuation);
      public void UnsafeOnCompleted(Action continuation) => _thread.Enqueue(continuation);
   }
}
