using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Internals.SystemBX.ThreadingBX.TasksBX;
using Compze.Tessaging._internal.Transport;
using Compze.Threading.ResourceAccess;
using Compze.Threading.Tasks;

namespace Compze.Tessaging._private.SystemBX.ThreadingBX;

//todo: whether this belongs in this project is an open question
interface ITaskRunner
{
   void Run(string taskName, Action action);
   ///<summary>Runs <paramref name="asyncAction"/> as a tracked background task: started on a thread-pool thread, tracked until<br/>
   /// the whole async work completes. What the task does is Compze's own machinery, which catches what it expects, so an<br/>
   /// exception that escapes it is a fatal failure (<see cref="FatalFailures"/>).</summary>
   ///<remarks>When supplied, <paramref name="afterReportingFailure"/> runs once the fatal failure has been reported.
   /// Use it to release work the endpoint joins at stop, so the join cannot finish before it knows the cause.</remarks>
   void Run(string taskName, Func<Task> asyncAction, Action? afterReportingFailure = null) => _ = RunAsync(taskName, asyncAction, afterReportingFailure);
   ///<summary>Starts the tracked work and completes after its outcome has been reported.</summary>
   Task RunAsync(string taskName, Func<Task> asyncAction, Action? afterReportingFailure = null);
   ///<summary>Runs <paramref name="threadLoop"/> on a thread of its own, named <paramref name="threadName"/>, and returns a task that<br/>
   /// completes when the thread ends, so the end can be awaited without holding a thread. The loop catches its own stop's<br/>
   /// cancellation; any exception that ends it, other than the interruption the task runner's disposal causes, is a fatal<br/>
   /// failure (<see cref="FatalFailures"/>), so the task always completes successfully.</summary>
   ///<remarks>Requires a <paramref name="priority"/> of at least <see cref="ThreadPriority.Normal"/>. A stop waits for the thread to end,<br/>
   /// and <see cref="Thread.Start()"/> for it to start. While threads of a higher priority keep every processor busy, Windows gives one of<br/>
   /// a lower priority a processor only about every 2.5 seconds (measured 2026-12-24), so either wait can then last for seconds.</remarks>
   Task RunOnNamedThreadAsync(string threadName, ThreadStart threadLoop, ThreadPriority priority = ThreadPriority.Normal);
}

static class TaskRunnerRegistrar
{
   public static IComponentRegistrar TaskRunner(this IComponentRegistrar registrar)
      => registrar.Register(TaskRunnerCore.RegisterWith);

   internal sealed class TaskRunnerCore : ITaskRunner, IDisposable
   {
      public static void RegisterWith(IComponentRegistrar registrar)
         => registrar.Register(Singleton.For<ITaskRunner>().CreatedBy((FatalFailures fatalFailures) => new TaskRunnerCore(fatalFailures)));

      readonly FatalFailures _fatalFailures;
      readonly IThreadShared<List<Thread>> _threads = IThreadShared.New(new List<Thread>());
      readonly IAwaitableThreadShared<HashSet<Task>> _inProgressTasks = IAwaitableThreadShared.New(new HashSet<Task>());

      ///<summary>A task runner of its own, outside any endpoint's container, such as a <see cref="StandaloneConnectionListener"/>'s.<br/>
      /// Its creator disposes it.</summary>
      internal TaskRunnerCore(FatalFailures fatalFailures) => _fatalFailures = fatalFailures;

      public void Run(string taskName, Action action) => _ = RunAsync(taskName, () =>
      {
         action();
         return Task.CompletedTask;
      });

      public Task RunAsync(string taskName, Func<Task> asyncAction, Action? afterReportingFailure = null)
      {
         var task = Task.RunOnThreadPoolAsync(async () =>
         {
            try
            {
               await asyncAction().caf();
            }
#pragma warning disable CA1031 //The boundary where a background task's failure is surfaced: as a fatal failure, which stops the endpoint.
            catch(Exception exception)
            {
#pragma warning restore CA1031
               _fatalFailures.Report(new TaskRunnerException(exception, $"Running task {taskName} threw exception"));
               if(afterReportingFailure != null) Run($"After failure of {taskName}", afterReportingFailure);
            }
         });

         _inProgressTasks.Update(it => it.Add(task));
         _ = task.ContinueWithAsync(_ => _inProgressTasks.Update(it => it.Remove(task))); //While surprising to me, completedTask and task are NOT the same object.
         return task;
      }

      public Task RunOnNamedThreadAsync(string threadName, ThreadStart threadLoop, ThreadPriority priority = ThreadPriority.Normal)
      {
         Argument.Assert(priority >= ThreadPriority.Normal, $"The thread {threadName} can't have the priority {priority}: a stop waits for it to end, and while other threads keep every processor busy, a thread of lower than normal priority may not run for seconds.");
         //Continuations run asynchronously, so code awaiting the thread's end never runs on the ending thread itself.
         var threadEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
         var thread = new Thread(() =>
                      {
                         try
                         {
                            threadLoop.Invoke();
                         }
                         //The task runner's own disposal interrupts a thread still running. A loop ends on its own stop's cancellation
                         //itself, as only it knows its stop's token: a cancellation that escapes it is not its stop's, and fatal.
                         catch(ThreadInterruptedException)
                         {
                            this.Log().Info($"Thread: {threadName} is terminating because the task runner's disposal interrupted it.");
                         }
#pragma warning disable CA1031 //The boundary where a background loop's failure is surfaced: as a fatal failure, which stops the endpoint.
                         catch(Exception exception)
                         {
#pragma warning restore CA1031
                            _fatalFailures.Report(exception);
                         }
                         finally
                         {
                            threadEnded.SetResult();
                         }
                      })
                      {
                         Name = threadName,
                         Priority = priority
                      };

         _threads.Locked(it => it.Add(thread));
         thread.Start();
         return threadEnded.Task;
      }

      readonly CancellationTokenSource _cancellationTokenSource = new();

      public void Dispose()
      {
         var threads = _threads.Locked(threads => threads.ToArray());
         threads.Where(it => it.IsAlive)
                .ForEach(it => it.Interrupt());
         threads.Where(it => it.IsAlive)
                .ForEach(it => it.Join());
         _inProgressTasks.Await(it => !it.Any());

         _cancellationTokenSource.Dispose();
      }
   }
}
