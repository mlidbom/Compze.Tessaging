using Compze.Internals.Contracts;
using Compze.Tests.Infrastructure.Diagnostics;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading.Testing;
using static Compze.Internals.Contracts.Contract;

namespace Compze.Tests.Infrastructure.Threading;

public static class ExhaustedThreadPoolBX
{
   extension(ExhaustedThreadPool)
   {
      public static TResult RunWithTimeoutDump<TResult>(Func<TResult> call)
      {
         RequireInlineSocketCompletionsForLinuxDatabaseServers();
         return ExhaustedThreadPool.Run(call, diagnoseLateCall: DumpProcess);
      }

      public static void RunWithTimeoutDump(Action call)
      {
         RequireInlineSocketCompletionsForLinuxDatabaseServers();
         ExhaustedThreadPool.Run(call, diagnoseLateCall: DumpProcess);
      }
   }

   static Func<string> DumpProcess(Thread callThread)
   {
      var dump = TestProcessDump.Write("a call late with the thread pool exhausted");
      return () =>
      {
         var stack = TestProcessDump.GetManagedThreadStack(dump, callThread.ManagedThreadId);
         dump.Delete();
         return $"Where the call's thread waited, while it was late:{Environment.NewLine}{stack}";
      };
   }

   static void RequireInlineSocketCompletionsForLinuxDatabaseServers()
   {
      if(OperatingSystem.IsLinux() && TestCasePluggableComponentsExtractor.TryExtractPluggableComponents()?.SqlLayer is SqlLayer.MsSql or SqlLayer.MySql or SqlLayer.PgSql)
         State.Assert(Environment.GetEnvironmentVariable("DOTNET_SYSTEM_NET_SOCKETS_INLINE_COMPLETIONS") == "1",
                      () => "Run WithEveryThreadPoolThreadHeld server specifications in a separate test process started with DOTNET_SYSTEM_NET_SOCKETS_INLINE_COMPLETIONS=1. " +
                            "On Linux, synchronous database I/O can otherwise wait for one of the workers that this occupies.");
   }
}
