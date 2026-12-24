using Compze.Internals.Contracts;
using Compze.Tests.Infrastructure.Diagnostics;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading.Testing;
using static Compze.Internals.Contracts.Contract;

namespace Compze.Tests.Infrastructure.Threading;

///<summary>Runs of <see cref="ExhaustedThreadPool"/> as this repository's specifications need them: a late call leaves the evidence of why,<br/>
/// and on Linux a database server's reply needs no thread-pool thread.</summary>
public static class ExhaustedThreadPoolBX
{
   extension(ExhaustedThreadPool)
   {
      ///<summary>Like <see cref="ExhaustedThreadPool.Run{TResult}"/>, except that when <paramref name="call"/> is late, it writes a<br/>
      /// <see cref="TestProcessDump"/> while the thread pool is still exhausted, and the <see cref="TimeoutException"/>'s message says where<br/>
      /// the call's thread waited then.</summary>
      ///<remarks>On Linux, a specification that uses a database server must run in a test process started with<br/>
      /// <c>DOTNET_SYSTEM_NET_SOCKETS_INLINE_COMPLETIONS=1</c>: this throws in any other.</remarks>
      public static TResult RunWithTimeoutDump<TResult>(Func<TResult> call)
      {
         RequireInlineSocketCompletionsForLinuxDatabaseServers();
         return ExhaustedThreadPool.Run(call, diagnoseLateCall: DumpProcess);
      }

      ///<summary>Like <see cref="RunWithTimeoutDump{TResult}"/>, for a call that returns nothing.</summary>
      public static void RunWithTimeoutDump(Action call)
      {
         RequireInlineSocketCompletionsForLinuxDatabaseServers();
         ExhaustedThreadPool.Run(call, diagnoseLateCall: DumpProcess);
      }
   }

   ///<summary>Writes the dump, and returns what reads from it where <paramref name="callThread"/> waited. It can be read only once the pool is<br/>
   /// released: on Windows at least, reading a dump's threads waits for a thread-pool thread.</summary>
   ///<remarks>The dump is deleted once read: at about a hundred megabytes for each late call, the dumps of a run with many<br/>
   /// would swamp the folder CI uploads.</remarks>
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
