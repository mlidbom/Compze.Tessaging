using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Internals.SystemBX.ThreadingBX.TasksBX;
using Compze.Threading.ResourceAccess;
using Compze.Threading.Tasks;

namespace Compze.Tessaging._private.SystemBX.ThreadingBX;

//todo: whether this belongs in this project is an open question
interface ITaskRunner
{
   void Run(string taskName, Action action);
   void Run(string taskName, Func<Task> asyncAction, Action? afterReportingFailure = null) => _ = RunAsync(taskName, asyncAction, afterReportingFailure);
   ///<summary>Reports an exception as a fatal failure, which stops the endpoint. The returned task then still completes successfully.</summary>
   Task RunAsync(string taskName, Func<Task> asyncAction, Action? afterReportingFailure = null);
   ///<summary>Reports an exception as a fatal failure, which stops the endpoint. The returned task then still completes successfully.</summary>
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
#pragma warning disable CA1031 //Any failure of a background task is reported here as a fatal failure, which stops the endpoint.
            catch(Exception exception)
            {
#pragma warning restore CA1031
               _fatalFailures.Report(new TaskRunnerException(exception, $"Running task {taskName} threw exception"));
               if(afterReportingFailure != null) Run($"After failure of {taskName}", afterReportingFailure);
            }
         });

         _inProgressTasks.Update(it => it.Add(task));
         _ = task.ContinueWithAsync(_ => _inProgressTasks.Update(it => it.Remove(task))); //Removes the captured task, because the task that is passed to the continuation is not the same object.
         return task;
      }

      public Task RunOnNamedThreadAsync(string threadName, ThreadStart threadLoop, ThreadPriority priority = ThreadPriority.Normal)
      {
         Argument.Assert(priority >= ThreadPriority.Normal, $"The thread {threadName} cannot have the priority {priority}. The priority must not be lower than normal: a stop waits for the thread to end, and a thread with a lower priority might not run for seconds while other threads use all processors.");
         //Continuations run asynchronously, so code awaiting the thread's end never runs on the ending thread itself.
         var threadEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
         var thread = new Thread(() =>
                      {
                         try
                         {
                            threadLoop.Invoke();
                         }
                         //The disposal of the task runner interrupts the threads that are still running. A loop must end by
                         //itself when its own stop cancels its token, because only the loop knows that token. So a cancellation
                         //that escapes from a loop wasn't caused by its stop, and is fatal.
                         catch(ThreadInterruptedException)
                         {
                            this.Log().Info($"Thread: {threadName} is terminating because the task runner's disposal interrupted it.");
                         }
#pragma warning disable CA1031 //Any failure of a background loop is reported here as a fatal failure, which stops the endpoint.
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
