using Compze.Tests.Infrastructure.Matrix;
using Compze.Tessaging.Endpoints;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._private.EndpointCatalog;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications;

public class Given_a_domain_database_storing_a_crashed_process_catalog_entry : UniversalTestBase
{
   readonly TestingEndpointHost _host;
   readonly ExactlyOnceEndpoint _restartedEndpoint;

   public Given_a_domain_database_storing_a_crashed_process_catalog_entry()
   {
      _host = MatrixEndpointHost.Create();
      _restartedEndpoint = _host.RegisterEndpoint(new RestartedEndpointDeclaration());
   }

   class RestartedEndpointDeclaration : ExactlyOnceEndpointDeclaration<RestartedEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "Reborn";
      public static EndpointId Id => new(Guid.Parse("3F8A61D2-5C49-4B70-A8E3-16D9F2B75C08"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();
   }

   //The crash is scripted through the catalog sql layer: a predecessor took the process lock - which records its holder -
   //and then vanished. Disposing its hold reproduces exactly what a killed process leaves behind: the lock released by
   //the infrastructure, but its catalog entry and its record as the lock's holder still in place.
   protected override async Task InitializeAsyncInternal()
   {
      var catalog = _restartedEndpoint.ServiceLocator.Resolve<ITessagingSqlLayer.IEndpointCatalogSqlLayer>();
      await catalog.InitAsync();
      (await catalog.TryInsertEntryAsync(RestartedEndpointDeclaration.Name, RestartedEndpointDeclaration.Id, utcNow: DateTime.UtcNow - TimeSpan.FromHours(1))).Must().BeTrue();

      var crashedPredecessorHold = await catalog.TryTakeProcessLockAsync(EndpointProcessLock.GetLockName(RestartedEndpointDeclaration.Name), "running the endpoint as the crashed predecessor", _ => {});
      crashedPredecessorHold.Must().NotBeNull();
      await crashedPredecessorHold!.DisposeAsync();
   }

   protected override async Task DisposeAsyncInternal() => await _host.DisposeAsync();

   [PCT] public async Task the_endpoint_claims_the_free_lock_and_starts()
   {
      await _host.StartAsync();
      _restartedEndpoint.IsRunning.Must().BeTrue();
   }
}
