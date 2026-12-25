namespace Compze.Tessaging._private.SystemBX.ThreadingBX;

static class ExecutionContextBX
{
   extension(ExecutionContext)
   {
      internal static Task RunWithFlowSuppressedAsync(Func<Task> startWork)
      {
         if(ExecutionContext.IsFlowSuppressed()) return startWork();
         using(ExecutionContext.SuppressFlow()) return startWork();
      }
   }
}
