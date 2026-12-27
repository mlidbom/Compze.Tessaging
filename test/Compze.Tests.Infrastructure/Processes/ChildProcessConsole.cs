namespace Compze.Tests.Infrastructure.Processes;

public static class ChildProcessConsole
{
   public static Task ReadOnDedicatedThreadAsync(StreamReader stream, string threadName, Action<string> onLine)
   {
      var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      new Thread(() =>
      {
         while(stream.ReadLine() is {} line) onLine(line);
         ended.SetResult();
      }) { IsBackground = true, Name = threadName }.Start();
      return ended.Task;
   }
}
