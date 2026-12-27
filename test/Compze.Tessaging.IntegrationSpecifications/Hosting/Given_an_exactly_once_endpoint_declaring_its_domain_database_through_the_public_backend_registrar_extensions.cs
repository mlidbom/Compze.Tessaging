using Compze.Sql.MicrosoftSql.Testing;
using Compze.Sql.MySql.Testing;
using Compze.Sql.PostgreSql.Testing;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Hosting;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Threading.Tasks;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Sql.MicrosoftSql.Wiring;
using Compze.Sql.MySql.Wiring;
using Compze.Sql.PostgreSql.Wiring;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.MicrosoftSql.Wiring;
using Compze.Tessaging.MySql.Wiring;
using Compze.Tessaging.PostgreSql.Wiring;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using System.Diagnostics;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Hosting;

public class Given_an_exactly_once_endpoint_declaring_its_domain_database_through_the_public_backend_registrar_extensions : UniversalTestBase
{
   readonly IDependencyInjectionContainer _root;
   readonly IEndpointHost _host;
   readonly ExactlyOnceEndpoint _endpoint;
   bool _wasTommandHandled;

   public Given_an_exactly_once_endpoint_declaring_its_domain_database_through_the_public_backend_registrar_extensions()
   {
      //The test databases are registered in a root container that outlives the endpoint, as the documentation of their packages
      //requires. The endpoint's process lock is released after its container has been disposed, on a database session that the
      //pool opened.
      _root = CreateRootBuilder().Build();
      _host = EndpointHost.Production.Create(() => _root.CreateCloneContainerBuilder(), new PublicBackendRegistrarEnvironment());

      _endpoint = _host.RegisterEndpoint(new PublicApiDomainDatabaseEndpointDeclaration(this));
   }

   static IContainerBuilder CreateRootBuilder()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      _ = TestEnv.SqlLayer switch
      {
         SqlLayer.MsSql => builder.Registrar.MsSqlTestDatabases(),
         SqlLayer.MySql => builder.Registrar.MySqlTestDatabases(),
         SqlLayer.PgSql => builder.Registrar.PgSqlTestDatabases(TimeSpan.FromMinutes(30)),
         _ => throw new UnreachableException($"{TestEnv.SqlLayer} is not a {nameof(SqlLayer)}.")
      };
      return builder;
   }

   class PublicBackendRegistrarEnvironment : IEndpointEnvironment
   {
      public void Configure(EndpointBuilder endpointBuilder) =>
         endpointBuilder.ConfigureTransport(registrar => registrar.RegisterMatrixEndpointTransport());

      public void ConfigureDomainDatabase(ExactlyOnceEndpointBuilder endpointBuilder) =>
         endpointBuilder.ConfigurePersistence(registrar => DeclareDomainDatabaseUsingPublicExtensions(registrar, connectionStringName: endpointBuilder.Configuration.Id.ToString()));

      static IComponentRegistrar DeclareDomainDatabaseUsingPublicExtensions(IComponentRegistrar registrar, string connectionStringName) =>
         TestEnv.SqlLayer switch
         {
            SqlLayer.MsSql => registrar.MsSqlDomainDatabase(connectionStringName)
                                       .MsSqlTessagingSqlLayer(),
            SqlLayer.MySql => registrar.MySqlDomainDatabase(connectionStringName)
                                       .MySqlTessagingSqlLayer(),
            SqlLayer.PgSql => registrar.PgSqlDomainDatabase(connectionStringName)
                                       .PgSqlTessagingSqlLayer(),
            _ => throw new UnreachableException($"{TestEnv.SqlLayer} is not a {nameof(SqlLayer)}.")
         };
   }

   class PublicApiDomainDatabaseEndpointDeclaration : ExactlyOnceEndpointDeclaration<PublicApiDomainDatabaseEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "PublicApiDomainDatabase";
      public static EndpointId Id { get; } = new(Guid.Parse("C4A91B3E-7D20-45F8-9B6A-2E8D51C30F74"));

      readonly Given_an_exactly_once_endpoint_declaring_its_domain_database_through_the_public_backend_registrar_extensions _specification;
      internal PublicApiDomainDatabaseEndpointDeclaration(Given_an_exactly_once_endpoint_declaring_its_domain_database_through_the_public_backend_registrar_extensions specification) => _specification = specification;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand((PersistenceProbeTommand _) =>
          {
             _specification._wasTommandHandled = true;
             return Task.CompletedTask;
          });
   }

   protected override async Task InitializeAsyncInternal() => await _host.StartAsync().caf();

   protected override async Task DisposeAsyncInternal()
   {
      await _host.DisposeAsync().caf();
      await _root.DisposeAsync().caf();
   }

   [PCT] public void the_endpoint_starts_and_runs() => _endpoint.IsRunning.Must().BeTrue();

   [PCT] public async Task a_tommand_the_endpoint_sends_itself_is_handled_through_the_extension_declared_persistence()
   {
      await _endpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new PersistenceProbeTommand());
      _wasTommandHandled.Must().BeTrue();
   }

   protected internal class PersistenceProbeTommand : Remotable.ExactlyOnce.Tommand;
}
