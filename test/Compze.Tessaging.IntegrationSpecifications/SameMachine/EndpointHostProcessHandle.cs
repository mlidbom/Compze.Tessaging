using Compze.DbPool;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Net;
using System.Text;
using Compze.Internals.Contracts;
using Compze.Tests.Infrastructure.Diagnostics;
using Compze.Tests.Infrastructure.FileSystem;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Internals.Testing;
using Compze.Tests.Infrastructure.Processes;
using Microsoft.Diagnostics.NETCore.Client;
using NCrunch.Framework;
using Compze.Tests.SameMachine.EndpointHostProcess;
//The unqualified name Program silently resolves to the entry point xUnit v3 generates into THIS test assembly, not to the endpoint host process's class.
using EndpointHostProcessProgram = Compze.Tests.SameMachine.EndpointHostProcess.Program;

namespace Compze.Tessaging.IntegrationSpecifications.SameMachine;

sealed class EndpointHostProcessHandle : IAsyncDisposable
{
   readonly Process _process;
   readonly CapturedConsoleStream _standardOutput = new();
   readonly CapturedConsoleStream _standardError = new();
   readonly TaskCompletionSource _externalWorkerStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
   readonly TaskCompletionSource<string> _registryServerFailure = new(TaskCreationOptions.RunContinuationsAsynchronously);
   readonly TaskCompletionSource _acceptDisabled = new(TaskCreationOptions.RunContinuationsAsynchronously);
   readonly TaskCompletionSource _specificationEndpointDiscovered = new(TaskCreationOptions.RunContinuationsAsynchronously);
   readonly TaskCompletionSource _testingHostCreated = new(TaskCreationOptions.RunContinuationsAsynchronously);
   readonly TaskCompletionSource<string> _endpointStartedAt = new(TaskCreationOptions.RunContinuationsAsynchronously);
   readonly TaskCompletionSource<string> _endpointFailure = new(TaskCreationOptions.RunContinuationsAsynchronously);
   readonly ConcurrentDictionary<int, TaskCompletionSource> _published = [];
   readonly Task _consoleCaptured;

   internal static EndpointHostProcessHandle Start(string registryName, DirectoryInfo workDirectory, string composition, DirectoryInfo? accountDirectory = null, SharedReservation? sharedDatabase = null, string? connectionSettings = null) =>
      new($"{registryName} \"{workDirectory.FullName}\" {Environment.ProcessId} {composition} {TestEnv.Transport}", accountDirectory: accountDirectory, sharedDatabase: sharedDatabase, connectionSettings: connectionSettings);

   internal static EndpointHostProcessHandle StartRegistryServer(DirectoryInfo workDirectory, bool enableAcceptRestriction = false) =>
      new($"{EndpointHostProcessProgram.RegistryServerMode} \"{workDirectory.FullName}\" {Environment.ProcessId}{(enableAcceptRestriction ? $" {EndpointHostProcessProgram.EnableAcceptRestriction}" : "")}",
          workDirectory);

   internal static EndpointHostProcessHandle StartTestingHostProcess(DirectoryInfo temporaryFolder, bool skipHostDisposal,
                                                                                         DirectoryInfo? parentTestDirectory = null) =>
      new($"{EndpointHostProcessProgram.TestingHostProcessMode}{(skipHostDisposal ? $" {EndpointHostProcessProgram.SkipHostDisposal}" : "")}",
          environmentVariables: new Dictionary<string, string?>
                                {
                                   ["TEMP"] = temporaryFolder.FullName,
                                   ["TMP"] = temporaryFolder.FullName,
                                   ["TMPDIR"] = temporaryFolder.FullName,
                                   [TestProcessDirectory.Variable] = parentTestDirectory?.FullName
                                });

   internal static EndpointHostProcessHandle StartTestingHostWithEndpointDatabase(DirectoryInfo temporaryFolder, DirectoryInfo accountFolder,
                                                                                                                   SharedReservation sharedDatabase) =>
      new($"{EndpointHostProcessProgram.TestingHostProcessMode} {EndpointHostProcessProgram.UseEndpointDatabase}",
          accountDirectory: accountFolder,
          sharedDatabase: sharedDatabase,
          environmentVariables: new Dictionary<string, string?>
                                {
                                   ["TEMP"] = temporaryFolder.FullName,
                                   ["TMP"] = temporaryFolder.FullName,
                                   ["TMPDIR"] = temporaryFolder.FullName,
                                   [TestProcessDirectory.Variable] = null
                                });

   readonly DirectoryInfo? _registryServerAddressDirectory;

   EndpointHostProcessHandle(string arguments, DirectoryInfo? registryServerAddressDirectory = null, DirectoryInfo? accountDirectory = null, SharedReservation? sharedDatabase = null, string? connectionSettings = null,
                             IReadOnlyDictionary<string, string?>? environmentVariables = null)
   {
      _registryServerAddressDirectory = registryServerAddressDirectory;
      var startInfo = new ProcessStartInfo("dotnet", $"\"{GetEndpointHostProcessDll()}\" {arguments}")
                      {
                         UseShellExecute = false,
                         CreateNoWindow = true,
                         RedirectStandardInput = true,
                         RedirectStandardOutput = true,
                         RedirectStandardError = true
                      };
      if(sharedDatabase != null)
      {
         startInfo.Environment[EndpointHostProcessProgram.SharedReservationVariable] = sharedDatabase.ToString();
         startInfo.Environment[EndpointHostProcessProgram.SharedReservationSqlLayerVariable] = TestEnv.SqlLayer.ToString();
         if(connectionSettings != null) startInfo.Environment[EndpointHostProcessProgram.ConnectionSettingsVariable] = connectionSettings;
      }
      if(accountDirectory != null)
      {
         accountDirectory.Create();
         startInfo.Environment[OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_DATA_HOME"] = accountDirectory.FullName;
      }
      //Under NCrunch, the endpoint host process's dependencies are instrumented for coverage and call NCrunch's runtime
      //assemblies. Those are in this test process's base directory, but are not among the endpoint host process's dependencies.
      //The endpoint host process resolves them from the directory that this variable names: see
      //Program.EnableNCrunchDependencyResolution in the endpoint host process.
      if(NCrunchEnvironment.NCrunchIsResident()) startInfo.Environment[EndpointHostProcessProgram.NCrunchRuntimeAssemblyDirectoryVariableName] = AppContext.BaseDirectory;
      foreach(var (name, value) in environmentVariables ?? new Dictionary<string, string?>())
      {
         if(value is null) startInfo.Environment.Remove(name);
         else startInfo.Environment[name] = value;
      }
      _process = ChildServiceProcess.Start(startInfo);
      _consoleCaptured = Task.WhenAll(
         ChildProcessConsole.ReadOnDedicatedThreadAsync(_process.StandardOutput, "The endpoint host process's standard output", line =>
         {
            _standardOutput.Append(line);
            if(line == EndpointHostProcessProgram.ExternalWorkerStarted) _externalWorkerStarted.TrySetResult();
            if(line == EndpointHostProcessProgram.AcceptDisabled) _acceptDisabled.TrySetResult();
            if(line == EndpointHostProcessProgram.SpecificationEndpointDiscovered) _specificationEndpointDiscovered.TrySetResult();
            if(line == EndpointHostProcessProgram.TestingHostCreated) _testingHostCreated.TrySetResult();
            if(line.StartsWith(EndpointHostProcessProgram.Published, StringComparison.Ordinal))
               GetPublicationCompletion(int.Parse(line[EndpointHostProcessProgram.Published.Length..], CultureInfo.InvariantCulture)).TrySetResult();
            if(line.StartsWith(EndpointHostProcessProgram.RegistryServerFailure, StringComparison.Ordinal))
               _registryServerFailure.TrySetResult(line[EndpointHostProcessProgram.RegistryServerFailure.Length..]);
            if(line.StartsWith(EndpointHostProcessProgram.EndpointStartedAt, StringComparison.Ordinal))
               _endpointStartedAt.TrySetResult(line[EndpointHostProcessProgram.EndpointStartedAt.Length..]);
            if(line.StartsWith(EndpointHostProcessProgram.EndpointFailure, StringComparison.Ordinal))
               _endpointFailure.TrySetResult(line[EndpointHostProcessProgram.EndpointFailure.Length..]);
         }),
         ChildProcessConsole.ReadOnDedicatedThreadAsync(_process.StandardError, "The endpoint host process's standard error", _standardError.Append));
   }

   internal void ThrowIfProcessExited()
   {
      if(!_process.HasExited) return;
      //refactor: Synchronous callers can observe exit before the last console lines arrive. Await _consoleCaptured
      //   when converting those callers to async, or have them use AwaitWhileItRunsAsync. WaitForExitAsync and
      //   AwaitWhileItRunsAsync already do so.
      throw new InvalidOperationException($"The endpoint host process exited prematurely with exit code {_process.ExitCode}.{Environment.NewLine}{ConsoleOutput}");
   }

   static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(60);
   static readonly TimeSpan AddressPollInterval = TimeSpan.FromMilliseconds(50);

   internal IPEndPoint AwaitRegistryServerAddress()
   {
      var addressFile = new FileInfo(Path.Combine(_registryServerAddressDirectory._assert().NotNull().FullName, EndpointHostProcessProgram.RegistryServerAddressFileName));
      var deadline = DateTime.UtcNow + StartupTimeout;
      string? address;
      while(!File.Exists(addressFile.FullName) || (address = TryReadSharedFile(addressFile)) == null)
      {
         ThrowIfProcessExited();
         if(DateTime.UtcNow > deadline) throw new TimeoutException($"The endpoint host process wrote no registry server address that could be read within {StartupTimeout}.{Environment.NewLine}{ConsoleOutput}");
         Thread.Sleep(AddressPollInterval);
      }
      return IPEndPoint.Parse(address);
   }

   static string? TryReadSharedFile(FileInfo file)
   {
      try
      {
         using var reader = new StreamReader(new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
         return reader.ReadToEnd();
      }
      //Catches only a sharing violation. The endpoint host process closes the file before it renames it into place, so another
      //process is holding the file, and will release it.
      catch(IOException sharingViolation) when(sharingViolation.HResult == SharingViolation)
      {
         return null;
      }
   }

   const int SharingViolation = unchecked((int)0x80070020);

   internal async Task DisableRegistryServerAcceptAsync(CancellationToken cancellationToken)
   {
      await _process.StandardInput.WriteLineAsync(EndpointHostProcessProgram.DisableAcceptCommand);
      await AwaitProcessSignalAsync(_acceptDisabled.Task.WaitAsync(cancellationToken), "forbid itself to accept connections", cancellationToken);
   }

   internal async Task<string> AwaitRegistryServerFailureTypeAsync(CancellationToken cancellationToken)
   {
      await AwaitProcessSignalAsync(_registryServerFailure.Task.WaitAsync(cancellationToken), "say that its registry server stopped on a failure", cancellationToken);
      return await _registryServerFailure.Task;
   }

   internal int ProcessId => _process.Id;

   internal async Task<string> AwaitEndpointAddressAsync(CancellationToken cancellationToken)
   {
      await AwaitProcessSignalAsync(_endpointStartedAt.Task.WaitAsync(cancellationToken), "start its endpoint", cancellationToken);
      return await _endpointStartedAt.Task;
   }

   internal async Task<string> AwaitEndpointFailureAsync(CancellationToken cancellationToken)
   {
      await AwaitProcessSignalAsync(_endpointFailure.Task.WaitAsync(cancellationToken), "say that its endpoint stopped on a failure", cancellationToken);
      return await _endpointFailure.Task;
   }

   internal async Task AwaitReadyToAnnounceAsync(NamedPipeServerStream permission)
   {
      using var startupCancellation = new CancellationTokenSource(StartupTimeout);
      await AwaitProcessSignalAsync(permission.WaitForConnectionAsync(startupCancellation.Token), "reach address announcement", startupCancellation.Token);
   }

   internal async Task AwaitProcessSignalAsync(Task signal, string operation, CancellationToken cancellationToken)
   {
      var exited = _process.WaitForExitAsync(cancellationToken);
      await Task.WhenAny(signal, exited);
      if(signal.IsCompletedSuccessfully) return;

      if(_process.HasExited)
      {
         await _consoleCaptured;
         throw new InvalidOperationException($"The endpoint host process did not {operation}: it exited first, with exit code {_process.ExitCode}.{Environment.NewLine}{ConsoleOutput}");
      }

      if(cancellationToken.IsCancellationRequested)
         throw new TimeoutException($"The endpoint host process did not {operation} in time, and is still running. {CaptureProcessDump(operation)}{Environment.NewLine}{ConsoleOutput}");

      await signal;
   }

   string CaptureProcessDump(string operation)
   {
      try
      {
         return $"Its dump is at {TestProcessDump.WriteProcessDump(_process.Id, $"Endpoint host process did not {operation}").FullName}.";
      }
      catch(DiagnosticsClientException dumpFailure)
      {
         return $"Its dump could not be written: {dumpFailure}";
      }
   }

   internal string ConsoleOutput => $"""
      --- endpoint host process standard output ---
      {_standardOutput}
      --- endpoint host process standard error ---
      {_standardError}
      """;

   internal async Task<int> WaitForExitAsync(CancellationToken cancellationToken)
   {
      await _process.WaitForExitAsync(cancellationToken);
      await _consoleCaptured.WaitAsync(cancellationToken);
      return _process.ExitCode;
   }

   internal Task AwaitExternalWorkerStartupAsync(CancellationToken cancellationToken) =>
      AwaitProcessSignalAsync(_externalWorkerStarted.Task.WaitAsync(cancellationToken), "start its outside worker", cancellationToken);

   internal Task AwaitSpecificationEndpointDiscoveryAsync(CancellationToken cancellationToken) =>
      AwaitProcessSignalAsync(_specificationEndpointDiscovered.Task.WaitAsync(cancellationToken), "discover the specification's endpoint", cancellationToken);

   internal async Task PublishAsync(int number, CancellationToken cancellationToken)
   {
      await _process.StandardInput.WriteLineAsync(EndpointHostProcessProgram.Publish + number.ToString(CultureInfo.InvariantCulture));
      await AwaitProcessSignalAsync(GetPublicationCompletion(number).Task.WaitAsync(cancellationToken), $"publish tevent {number}", cancellationToken);
   }

   TaskCompletionSource GetPublicationCompletion(int number) => _published.GetOrAdd(number, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

   internal Task AwaitTestingHostCreationAsync(CancellationToken cancellationToken) =>
      AwaitProcessSignalAsync(_testingHostCreated.Task.WaitAsync(cancellationToken), "make its testing host", cancellationToken);

   internal async Task<int> EndTestProcessAsync(CancellationToken cancellationToken)
   {
      _process.StandardInput.Close();
      return await WaitForExitAsync(cancellationToken);
   }

   internal Task HandOverToSuccessorAsync(TimeSpan successorAnnouncementTimeout, CancellationToken cancellationToken) =>
      SendStopCommandAsync(EndpointHostProcessProgram.HandOverToSuccessorCommand + ((int)successorAnnouncementTimeout.TotalMilliseconds).ToString(CultureInfo.InvariantCulture), cancellationToken);

   internal Task StopWithoutSuccessorAsync(CancellationToken cancellationToken) =>
      SendStopCommandAsync(EndpointHostProcessProgram.StopWithoutSuccessorCommand, cancellationToken);

   async Task SendStopCommandAsync(string line, CancellationToken cancellationToken)
   {
      await _process.StandardInput.WriteLineAsync(line);
      var exitCode = await WaitForExitAsync(cancellationToken);
      if(exitCode != 0) throw new InvalidOperationException($"The endpoint host process failed to stop its endpoint as requested by '{line}': it exited with exit code {exitCode}.{Environment.NewLine}{ConsoleOutput}");
   }

   internal string StandardError => _standardError.ToString();

   internal Task RequestExternalWorkStopAsync() => _process.StandardInput.WriteLineAsync("begin-stop");

   internal async Task StopExternalWorkerGracefullyAsync(CancellationToken cancellationToken)
   {
      await _process.StandardInput.WriteLineAsync("stop");
      if(await WaitForExitAsync(cancellationToken) != 0) throw new InvalidOperationException(ConsoleOutput);
   }

   public async ValueTask DisposeAsync()
   {
      if(!_process.HasExited) _process.Kill(entireProcessTree: true);
      await _process.WaitForExitAsync();
      await _consoleCaptured;
      _process.Dispose();
   }

   static string GetEndpointHostProcessDll()
   {
      if(NCrunchEnvironment.NCrunchIsResident())
      {
         var workspaceDll = typeof(HostProcessTommand).Assembly.Location;
         var hasLocalDependencies = File.Exists(Path.Combine(Path.GetDirectoryName(workspaceDll)._assert().NotNull(), "Compze.Tessaging.dll"));
         return hasLocalDependencies
                   ? workspaceDll
                   : throw new FileNotFoundException($"The endpoint host process's NCrunch workspace output '{workspaceDll}' is missing its dependencies, so it cannot run standalone. Its .v3.ncrunchproject file must set CopyReferencedAssembliesToWorkspace to True.");
      }

      var siblingOutputDll = Path.Combine(AppContext.BaseDirectory.Replace("Compze.Tessaging.IntegrationSpecifications", "Compze.Tests.SameMachine.EndpointHostProcess", StringComparison.Ordinal),
                                          "Compze.Tests.SameMachine.EndpointHostProcess.dll");
      return File.Exists(siblingOutputDll)
                ? siblingOutputDll
                : throw new FileNotFoundException($"The endpoint host process build output was not found at '{siblingOutputDll}'. Building the solution produces it.");
   }

   class CapturedConsoleStream
   {
      readonly StringBuilder _capturedText = new();

      internal void Append(string line)
      {
         lock(_capturedText) _capturedText.AppendLine(line);
      }

      public override string ToString()
      {
         lock(_capturedText) return _capturedText.ToString();
      }
   }
}
