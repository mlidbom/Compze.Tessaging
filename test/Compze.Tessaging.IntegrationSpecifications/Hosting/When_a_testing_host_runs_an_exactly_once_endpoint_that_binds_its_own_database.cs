using Compze.Internals.Contracts;
using Compze.DbPool;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Sql.Testing;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.FileSystem;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tessaging.IntegrationSpecifications.SameMachine;
using Compze.Tests.SameMachine.EndpointHostProcess;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Hosting;

public class When_a_testing_host_runs_an_exactly_once_endpoint_that_binds_its_own_database : UniversalTestBase
{
   static readonly TimeSpan ProcessTimeout = TimeSpan.FromSeconds(60);
   readonly TemporaryDirectory _tempFolder = new();
   readonly TemporaryDirectory _accountFolder = new();

   readonly IDependencyInjectionContainer _rootContainer = TestEnv.DIContainer.CreateTestingContainerBuilder()
                                                                  ._mutate(it => it.Registrar.RegisterMatrixDbPoolIfNeeded(TestDatabaseSchemas.CreatedByUsers))
                                                                  .Build();

   EndpointHostProcessHandle? _testProcess;

   EndpointHostProcessHandle TestProcess => _testProcess._assert().NotNull();

   protected override async Task InitializeAsyncInternal()
   {
      var endpointDatabase = await _rootContainer.RootResolver.Resolve<IDbPool>().GetDatabase(EndpointHostProcessEndpointIdentity.Id.ToString()).ShareReservationAsync();
      _testProcess = EndpointHostProcessHandle.StartTestingHostWithEndpointDatabase(_tempFolder.Directory, _accountFolder.Directory,
                                                                                                                       endpointDatabase);
      using var startupCancellation = new CancellationTokenSource(ProcessTimeout);
      await TestProcess.AwaitEndpointAddressAsync(startupCancellation.Token);
   }

   protected override async Task DisposeAsyncInternal()
   {
      try
      {
         if(_testProcess != null)
         {
            using var exitCancellation = new CancellationTokenSource(ProcessTimeout);
            await _testProcess.EndTestProcessAsync(exitCancellation.Token);
            await _testProcess.DisposeAsync();
         }
         await _rootContainer.DisposeAsync();
      }
      finally
      {
         _tempFolder.Dispose();
         _accountFolder.Dispose();
      }
   }

   DirectoryInfo TestTommandRunnerLockFolder => new(Path.Combine(_tempFolder.Directory.FullName, "Compze", "Tests", "TommandRunners"));

   DirectoryInfo AccountCompzeFolder => new(Path.Combine(_accountFolder.Directory.FullName, "Compze"));

   static IReadOnlyList<string> GetFiles(DirectoryInfo folder) =>
      folder.Exists ? [..folder.EnumerateFiles("*", SearchOption.AllDirectories).Select(it => Path.GetRelativePath(folder.FullName, it.FullName))] : [];

   [PCT] public void the_endpoints_tommand_runner_lock_is_in_the_folder_of_the_tommand_runner_locks_of_tests_in_its_temp_folder() =>
      GetLockHolderDescriptions(TestTommandRunnerLockFolder).Must().Satisfy(it => it.Any(description => description.Contains(EndpointHostProcessEndpointIdentity.Id.ToString(), StringComparison.Ordinal)));

   static IReadOnlyList<string> GetLockHolderDescriptions(DirectoryInfo folder) =>
      folder.Exists ? [..folder.EnumerateFiles("*.holder", SearchOption.AllDirectories).Select(it => File.ReadAllText(it.FullName))] : [];

   [PCT] public void nothing_is_in_the_Compze_folder_of_the_account_running_it() =>
      GetFiles(AccountCompzeFolder).Must().BeEmpty();
}
