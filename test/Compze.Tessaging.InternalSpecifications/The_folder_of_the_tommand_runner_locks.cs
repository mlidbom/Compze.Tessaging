using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.TransactionsBX;
using Compze.Must;
using Compze.SystemBX;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.TessageBus.AtLeastOnce;
using Compze.Tessaging.TessageBus._internal.AtLeastOnce;
using Compze.Tessaging.TessageBus._private.AtLeastOnce;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.FileSystem;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Interprocess;
using static Compze.Must.MustActions;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications;

public class The_folder_of_the_tommand_runner_locks : UniversalTestBase
{
   const int ConcurrentEndpointCount = 10;
   readonly DirectoryInfo _folder = TestProcessDirectory.GetOrCreateSubdirectory("TommandRunnerLockFolders").CreateSubdirectory(Guid.NewGuid().ToString("N"));
   readonly List<TestingEndpointHost> _hosts = [];
   Guid _legacyGenerationStoreId;

   protected override async Task DisposeAsyncInternal()
   {
      foreach(var host in _hosts) await host.DisposeAsync();
      _folder.Delete(recursive: true);
   }

   [PCT] public async Task retains_no_lock_file_once_an_endpoint_has_stopped()
   {
      var host = await StartWorkerAsync();
      await host.DisposeAsync();
      GetLockFiles().Must().BeEmpty();
   }

   [PCT] public async Task many_endpoints_start_and_stop_at_once()
   {
      var hosts = await Task.WhenAll(1.Through(ConcurrentEndpointCount).Select(_ => StartWorkerAsync()));
      await Task.WhenAll(hosts.Select(it => it.DisposeAsync().AsTask())).WaitAsync(TimeSpan.FromSeconds(30));
   }

   [PCT] public async Task a_start_takes_over_a_generation_an_earlier_version_of_Tessaging_left_open_on_this_machine_when_no_process_holds_its_runner_lock()
   {
      var host = await CreateWorkerWithOpenLegacyGenerationAsync();
      await host.StartAsync();
   }

   [PCT] public async Task a_start_is_rejected_while_a_process_holds_the_runner_lock_of_an_earlier_version_of_Tessaging_whose_generation_is_open()
   {
      var host = await CreateWorkerWithOpenLegacyGenerationAsync();
      using(await IProcessLock.New(new FileInfo(Path.Combine(_folder.FullName, $"{Worker.Id}-{_legacyGenerationStoreId:N}.lock")))
                              .TakeAsync("standing in for a process of an earlier version of Tessaging that runs the endpoint", WaitTimeout.Seconds(30)))
      {
         (await InvokingAsync(() => host.StartAsync()).Must().ThrowAsync<Exception>()).Which.ToString().Must().Contain("A process with a version of Tessaging before 0.40.0-alpha is running it on this machine");
      }
   }

   async Task<TestingEndpointHost> CreateWorkerWithOpenLegacyGenerationAsync()
   {
      var legacyLockDomainId = Guid.NewGuid();
      await File.WriteAllTextAsync(Path.Combine(_folder.FullName, "lock-domain.id"), legacyLockDomainId.ToString("D"));
      var host = MatrixEndpointHost.Create();
      _hosts.Add(host);
      var endpoint = host.RegisterEndpoint(new Worker(_folder));
      var sql = endpoint.ServiceLocator.Resolve<ITessagingSqlLayer.IInboxSqlLayer>();
      await sql.InitAsync();
      _legacyGenerationStoreId = Guid.NewGuid();
      var machine = await TommandRunnerLockDomain.FindMachineIdAsync(CancellationToken.None);
      var ownership = new TommandRunnerOwnershipState(_legacyGenerationStoreId, legacyLockDomainId, Guid.NewGuid(), "an earlier version's process", machine);
      await TransactionScopeBX.ExecuteAsync(() => sql.WriteRunnerOwnershipAsync(ownership, insert: true, CancellationToken.None));
      return host;
   }

   async Task<TestingEndpointHost> StartWorkerAsync()
   {
      var host = MatrixEndpointHost.Create();
      _hosts.Add(host);
      host.RegisterEndpoint(new Worker(_folder));
      await host.StartAsync();
      return host;
   }

   string[] GetLockFiles() => [.._folder.EnumerateFiles("*.lock*", SearchOption.AllDirectories).Select(it => it.Name)];

   sealed class Worker(DirectoryInfo runnerLockFolder) : ExactlyOnceEndpointDeclaration<Worker>, IEndpointIdentity
   {
      readonly DirectoryInfo _runnerLockFolder = runnerLockFolder;

      public static string Name => "LockFolderWorker";

      public static EndpointId Id { get; } = new(Guid.NewGuid());

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();

      protected override void RegisterNonTransactionalAtLeastOnceTommandHandlers(INonTransactionalAtLeastOnceTommandHandlerRegistrar registrar) =>
         registrar.ForTommand<NonTransactionalTommand, ITommandHandlingAttempt>((_, _) => Task.FromResult(new TommandHandlerResult()),
                                                                                              new TommandExecutionPolicy<NonTransactionalTommand>
                                                                                              {
                                                                                                 HandlingAttemptTimeout = TimeSpan.FromMinutes(1), MaximumConcurrentHandlingAttempts = 1, RetryPolicy = RetryPolicy.GiveUpAfter(TimeSpan.Zero)
                                                                                              });

      protected override void Declare(ExactlyOnceEndpointBuilder endpoint) => endpoint.StoreTommandRunnerLocksIn(_runnerLockFolder);
   }
}
