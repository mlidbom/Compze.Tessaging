using System.Runtime.CompilerServices;
using Compze.Internals.Contracts;
using Compze.Threading;

namespace Compze.Tessaging._private.SystemBX.ThreadingBX;

///<summary>A thread that an async method can continue on with <c>await ownThread.SwitchToThread()</c>, to block there without holding a thread-pool<br/>
/// thread. The method goes on there until it awaits something that hasn't completed, after which <c>caf()</c> has it go on in the thread pool.</summary>
///<remarks>The thread lives until <see cref="Dispose"/>, rather than only until the method leaves it: when a thread ends, Windows cancels the I/O that it<br/>
/// began, such as a database command that the method awaits.</remarks>
sealed class OwnThread : IDisposable
{
   readonly IAwaitableMonitor _monitor = IAwaitableMonitor.New();
   readonly Queue<Action> _continuations = [];
   bool _disposed;
   readonly Thread _thread;

   internal OwnThread(string name)
   {
      _thread = new Thread(RunContinuations) { IsBackground = true, Name = name };
      _thread.UnsafeStart();
   }

   void RunContinuations()
   {
      while(AwaitNextContinuation() is {} continuation) continuation();
   }

   ///<summary>Returns null once the thread is to end.</summary>
   Action? AwaitNextContinuation() => _monitor.UpdateWhen(() => _continuations.Count > 0 || _disposed, () => _continuations.TryDequeue(out var continuation) ? continuation : null);

   void Enqueue(Action continuation) => _monitor.Update(() =>
   {
      State.NotDisposed(_disposed, this);
      _continuations.Enqueue(continuation);
   });

   ///<summary>Awaited, continues on this thread: at once if it is the current one.</summary>
   internal SwitchAwaitable SwitchToThread() => new(this);

   ///<summary>Ends the thread once it has run what it is running. No method can switch to it any more.</summary>
   public void Dispose() => _monitor.Update(() => { _disposed = true; });

   internal readonly struct SwitchAwaitable : ICriticalNotifyCompletion
   {
      readonly OwnThread _thread;
      internal SwitchAwaitable(OwnThread thread) => _thread = thread;

      public SwitchAwaitable GetAwaiter() => this;
      public bool IsCompleted => Thread.CurrentThread == _thread._thread;
      public void GetResult() {}

      //The compiler and the runtime flow the execution context of an async method themselves.
      public void OnCompleted(Action continuation) => _thread.Enqueue(continuation);
      public void UnsafeOnCompleted(Action continuation) => _thread.Enqueue(continuation);
   }
}
