using Compze.DbPool;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Sql.Testing;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.FileSystem;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.Sql;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tests.SameMachine.EndpointHostProcess;
using Compze.TypeIdentifiers.DependencyInjection;
using static Compze.Must.MustActions;
//The unqualified name Program silently resolves to the entry point xUnit v3 generates into THIS test assembly, not to the endpoint host process's class.
using EndpointHostProcessProgram = Compze.Tests.SameMachine.EndpointHostProcess.Program;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.SameMachine;

public class Given_an_exactly_once_endpoints_database_shared_with_another_process : UniversalTestBase
{
   static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(60);

   readonly TemporaryDirectory _workDirectory = new();

   readonly IDependencyInjectionContainer _rootContainer = TestEnv.DIContainer.CreateTestingContainerBuilder()
                                                                  ._mutate(it => it.Registrar.RegisterMatrixDbPoolIfNeeded(TestDatabaseSchemas.CreatedByUsers))
                                                                  .Build();

   IReservedDatabase EndpointDatabase => _rootContainer.RootResolver.Resolve<IDbPool>().GetDatabase(EndpointHostProcessEndpointIdentity.Id.ToString());

   class LocalEndpoint : ExactlyOnceEndpointDeclaration<EndpointHostProcessEndpointIdentity>
   {
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMappedTypesFromAssemblyContaining<HostProcessTommand>();
   }

   protected override async Task DisposeAsyncInternal()
   {
      try
      {
         await _rootContainer.DisposeAsync();
      }
      finally
      {
         _workDirectory.Dispose();
      }
   }

   async Task<EndpointHostProcessHandle> StartRemoteEndpointAsync()
   {
      var process = EndpointHostProcessHandle.Start(_workDirectory.Directory.Name, _workDirectory.Directory, EndpointHostProcessProgram.ExactlyOnceTessagingComposition,
                                                    sharedDatabase: await EndpointDatabase.ShareReservationAsync());
      try
      {
         using var startupCancellation = new CancellationTokenSource(StartupTimeout);
         await process.AwaitEndpointAddressAsync(startupCancellation.Token);
         return process;
      }
      catch
      {
         await process.DisposeAsync();
         throw;
      }
   }

   async Task<string> GetRemoteStartupOutputAsync()
   {
      await using var process = await StartRemoteEndpointAsync();
      return process.ConsoleOutput;
   }

   public class after_the_process_that_ran_the_endpoint_died : Given_an_exactly_once_endpoints_database_shared_with_another_process
   {
      protected override async Task InitializeAsyncInternal()
      {
         var processToKill = await StartRemoteEndpointAsync();
         await processToKill.DisposeAsync(); //Kills the process.
      }

      [PCT] public async Task another_process_starts_the_endpoint() =>
         (await GetRemoteStartupOutputAsync()).Must().Contain(EndpointHostProcessProgram.EndpointStartedAt);
   }

   public class after_releasing_the_endpoints_process_lock_failed_as_it_stopped : Given_an_exactly_once_endpoints_database_shared_with_another_process
   {
      readonly TestingEndpointHost _host;
      Exception _stopFailure = null!;

      public after_releasing_the_endpoints_process_lock_failed_as_it_stopped()
      {
         _host = MatrixEndpointHost.Create(_rootContainer);
         _host.RegisterEndpoint(new LocalEndpoint());
      }

      protected override async Task InitializeAsyncInternal()
      {
         await _host.StartAsync();
         using var failedRelease = InjectedDatabaseCommandFailure.FailNextCommand(EndpointDatabase, IsProcessLockRelease);
         _stopFailure = (await InvokingAsync(async () => await _host.DisposeAsync()).Must().ThrowAsync<Exception>()).Which;
      }

      protected override async Task DisposeAsyncInternal()
      {
         try
         {
            await _host.DisposeAsync();
         }
         finally
         {
            await base.DisposeAsyncInternal();
         }
      }

      static bool IsProcessLockRelease(string sql) =>
         sql.ContainsOrdinal("pg_advisory_unlock(@LockKey)") || sql.ContainsOrdinal("RELEASE_LOCK(@LockName)") || sql.ContainsOrdinal("sp_releaseapplock @Resource = @LockResource");

      [PCT] public void the_stop_fails_with_what_failed_the_release() => _stopFailure.ToString().Must().Contain(InjectedDatabaseCommandFailure.MissingTable);
      [PCT] public async Task another_process_starts_the_endpoint() =>
         (await GetRemoteStartupOutputAsync()).Must().Contain(EndpointHostProcessProgram.EndpointStartedAt);
   }
}
