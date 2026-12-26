using Compze.DependencyInjection;
using Compze.Must;
using Compze.Tessaging.SerializedDataMigrations.Specifications.TestInfrastructure;
using Compze.Tessaging.SerializedDataMigrations.Specifications.StoredTypes;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Tests.Infrastructure.Hosting;
using Compze.Tests.Infrastructure.Clock;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.SerializedDataMigrations.Specifications.Rejections;

public class A_migration_while_an_endpoint_runs : ApplicationDomainDatabase
{
   static readonly Receipt QueuedReceipt = new(Guid.NewGuid(), accepted: false, refusalReason: "Too late");

   InvalidOperationException? _rejection;
   object _tessageReadByRestartedArchive = null!;

   protected override async Task InitializeAsyncInternal()
   {
      using var registry = new TemporaryEndpointRegistry();
      var environment = new ApplicationEnvironment(registry.Registry);
      using var clock = new RunningFakeTimeProvider();
      var archive = new Archive(version: 0);
      await using(var archiveEndpoint = archive.Build(CreateContainerBuilder(0), environment))
      {
         await archiveEndpoint.StartAsync();
         await using(var clerkEndpoint = new Clerk(clock).Build(CreateContainerBuilder(0), environment))
         {
            await clerkEndpoint.StartAsync();
            await clerkEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new FileReceiptVersion0(QueuedReceipt.ToVersion0()));
            await archive.AwaitFailedHandlingAttemptsAsync(typeof(FileReceiptVersion0));
         }

         _rejection = await GetRejectionAsync(() => CreateMigrator().MigrateAsync());
      }

      var restartedArchive = new Archive(version: 0);
      await using var restartedArchiveEndpoint = restartedArchive.Build(CreateContainerBuilder(0), environment);
      await restartedArchiveEndpoint.StartAsync();
      _tessageReadByRestartedArchive = await restartedArchive.AwaitNextFailedTessageAsync();
   }

   [PCT] public void the_rejection_says_the_endpoint_runs() => _rejection!.Message.Must().Contain("The endpoint Archive is running");

   [PCT] public void the_build_of_version_0_still_reads_the_tommand_queued_in_the_inbox() =>
      ((FileReceiptVersion0)_tessageReadByRestartedArchive).Receipt.ToVersion1().Must().Be(QueuedReceipt);
}
