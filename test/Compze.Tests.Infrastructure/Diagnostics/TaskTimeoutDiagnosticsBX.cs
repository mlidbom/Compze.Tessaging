using Compze.Threading;
using Compze.Threading.Tasks;

namespace Compze.Tests.Infrastructure.Diagnostics;

public static class TaskTimeoutDiagnosticsBX
{
   extension(Task @this)
   {
      public async Task WaitWithTimeoutDumpAsync(TimeSpan timeout, string operationDescription)
      {
         var evidence = await Task.RunOnDedicatedThreadAsync(() => ((IAsyncResult)@this).AsyncWaitHandle.WaitOne(timeout)
                                                                        ? null
                                                                        : new TimeoutEvidence(operationDescription)).caf();
         if(evidence is null)
         {
            await @this.caf();
            return;
         }

         throw evidence.ToException(timeout);
      }
   }

   sealed class TimeoutEvidence
   {
      readonly string _operationDescription;
      readonly string _threadPoolState;
      readonly FileInfo _dumpFile;

      internal TimeoutEvidence(string operationDescription)
      {
         _operationDescription = operationDescription;
         _threadPoolState = ThreadPool.DescribeState();
         _dumpFile = TestProcessDump.Write($"timeout awaiting {operationDescription}");
      }

      internal TimeoutException ToException(TimeSpan timeout) =>
         new($"""
              {_operationDescription} did not complete within {timeout}.
              Thread pool when the timeout ran out: {_threadPoolState}
              A dump of the process, taken while it was still waiting, was written to: {_dumpFile.FullName}
              """);
   }
}
