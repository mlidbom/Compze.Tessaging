using System.Diagnostics;

namespace Compze.Tests.Infrastructure.XUnit;

public sealed class ExplicitTestProcess : IAsyncDisposable
{
   public const string SinglePassingTestSummary = "Total: 1, Errors: 0, Failed: 0, Skipped: 0, Not Run: 0";

   readonly Process _process;
   readonly Task<string> _standardOutput;
   readonly Task<string> _standardError;

   public static ExplicitTestProcess Start(Type testClass, string testMethod, IReadOnlyDictionary<string, string>? environmentVariables = null) =>
      new(testClass, testMethod, environmentVariables ?? new Dictionary<string, string>());

   public static async Task<string> RunAsync(Type testClass, string testMethod, TimeSpan timeout, IReadOnlyDictionary<string, string>? environmentVariables = null)
   {
      await using var test = Start(testClass, testMethod, environmentVariables);
      return await test.ReadOutputAfterExitAsync(timeout);
   }

   ExplicitTestProcess(Type testClass, string testMethod, IReadOnlyDictionary<string, string> environmentVariables)
   {
      var startInfo = new ProcessStartInfo("dotnet")
                      {
                         UseShellExecute = false,
                         CreateNoWindow = true,
                         RedirectStandardOutput = true,
                         RedirectStandardError = true,
                         ArgumentList = { "exec", testClass.Assembly.Location, "-method", $"{testClass.FullName}.{testMethod}", "-explicit", "only", "-noLogo", "-noColor" }
                      };
      foreach(var (name, value) in environmentVariables) startInfo.Environment[name] = value;

      _process = Process.Start(startInfo)!;
      _standardOutput = _process.StandardOutput.ReadToEndAsync();
      _standardError = _process.StandardError.ReadToEndAsync();
   }

   public int ProcessId => _process.Id;

   public bool HasExited => _process.HasExited;

   public Task WaitForExitAsync() => _process.WaitForExitAsync();

   public async Task<string> ReadOutputAfterExitAsync(TimeSpan timeout)
   {
      using var timeoutSource = new CancellationTokenSource(timeout);
      try
      {
         await _process.WaitForExitAsync(timeoutSource.Token);
      }
      catch(OperationCanceledException) when(timeoutSource.IsCancellationRequested)
      {
         await KillAsync();
         return $"The child process was killed after running for {timeout}:{Environment.NewLine}{await Output()}";
      }

      return $"{await Output()}{Environment.NewLine}Exit code: {_process.ExitCode}";
   }

   public async Task<string> KillAndReadOutputAsync()
   {
      await KillAsync();
      return await Output();
   }

   public async Task KillAsync()
   {
      if(!_process.HasExited) _process.Kill(entireProcessTree: true);
      await _process.WaitForExitAsync();
   }

   async Task<string> Output() => $"{await _standardOutput}{await _standardError}";

   public async ValueTask DisposeAsync()
   {
      await KillAsync();
      _process.Dispose();
   }
}
