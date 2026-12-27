using Compze.DependencyInjection;
using Compze.Must;
using Compze.Tessaging.SerializedDataMigrations.Specifications.TestInfrastructure;
using Compze.Tessaging.SerializedDataMigrations.Specifications.StoredTypes;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure.Clock;
using Compze.Tessaging.Tests.Infrastructure.Hosting;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.SerializedDataMigrations.Specifications.Rejections;

public class A_migration_of_tessages_of_a_type_its_program_doesnt_map : ApplicationDomainDatabase
{
   InvalidOperationException? _rejection;

   protected override async Task InitializeAsyncInternal()
   {
      using var registry = new TemporaryEndpointRegistry();
      var environment = new ApplicationEnvironment(registry.Registry);
      using var clock = new RunningFakeTimeProvider();
      var archive = new Archive(version: 0);
      await using(var archiveEndpoint = archive.Build(CreateContainerBuilder(0), environment))
      {
         await archiveEndpoint.StartAsync();
         await using var clerkEndpoint = new Clerk(clock).Build(CreateContainerBuilder(0), environment);
         await clerkEndpoint.StartAsync();
         await clerkEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new FileReceiptVersion0(new Receipt(Guid.NewGuid(), accepted: true, refusalReason: null).ToVersion0()));
         await archive.AwaitFailedHandlingAttemptsAsync(typeof(FileReceiptVersion0));
      }

      _rejection = await GetRejectionAsync(() => CreateMigrator(ApplicationBuilds.CreateTypeMap(ApplicationBuilds.Version1, excludedTypes: typeof(FileReceipt))).MigrateAsync());
   }

   static string LastKnownTypeName => $"{typeof(FileReceiptVersion0).FullName}, {typeof(FileReceiptVersion0).Assembly.GetName().Name}";

   [PCT] public void the_rejection_names_the_type_by_the_name_the_database_last_knew_it_by_in_the_archives_inbox() =>
      _rejection!.Message.Must().Contain($"The inbox of the endpoint Archive: {LastKnownTypeName}.");

   [PCT] public void the_rejection_names_the_type_in_the_clerks_outbox_saying_that_its_delivered_tessages_may_be_deleted() =>
      _rejection!.Message.Must().Contain($"The outbox of the endpoint Clerk: {LastKnownTypeName}. All tessages of this type there have been delivered, so you can delete them instead of mapping the type.");
}
