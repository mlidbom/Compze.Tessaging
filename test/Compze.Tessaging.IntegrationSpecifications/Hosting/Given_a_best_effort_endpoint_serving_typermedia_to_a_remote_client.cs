using Compze.Tessaging.Typermedia.Client;
using Compze.Tessaging.Endpoints;
using Compze.DependencyInjection.Abstractions;
using Compze.Hosting;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Threading.Tasks;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using static Compze.Must.MustActions;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Hosting;

public class Given_a_best_effort_endpoint_serving_typermedia_to_a_remote_client : UniversalTestBase
{
   readonly IEndpointHost _host;
   readonly BestEffortEndpoint _endpoint;
   TypermediaClient _client = null!;

   public Given_a_best_effort_endpoint_serving_typermedia_to_a_remote_client()
   {
      _host = EndpointHost.Production.Create(() => TestEnv.DIContainer.CreateTestingContainerBuilder(), MatrixBestEffortEnvironment.WithoutTopology());
      _endpoint = _host.RegisterEndpoint(new DatabaselessTypermediaEndpointDeclaration());
   }

   class DatabaselessTypermediaEndpointDeclaration : BestEffortEndpointDeclaration<DatabaselessTypermediaEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "DatabaselessTypermediaEndpoint";
      public static EndpointId Id { get; } = new(Guid.Parse("D2F9C1A4-6E83-4B57-9A02-8C5D41E7F6B0"));

      readonly List<UserResource> _registeredUsers = [];

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle
         .ForTuery((GetUserTuery tuery) => _registeredUsers.Single(user => user.Name == tuery.Name));

      protected override void RegisterTypermediaTommandHandlers(ITypermediaTommandHandlerRegistrar handle) => handle
         .ForTommand((RegisterUserTypermediaTommand tommand) =>
          {
             _registeredUsers.Add(new UserResource(tommand.Name));
             return new UserRegisteredConfirmationResource(tommand.Name);
          });
   }

   protected override async Task InitializeAsyncInternal()
   {
      await _host.StartAsync().caf();
      _client = MatrixTypermediaClient.Build(_endpoint.Address!, registrar => registrar.RequireIntegrationSpecificationTypeMappings());
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _client.DisposeAsync().caf();
      await _host.DisposeAsync().caf();
   }

   [PCT] public void a_remote_client_registers_a_user_and_reads_it_back()
   {
      var confirmation = _client.Navigator.Post(RegisterUserTypermediaTommand.Create("first-user"));
      confirmation.Name.Must().Be("first-user");

      var user = _client.Navigator.Get(new GetUserTuery("first-user"));
      user.Name.Must().Be("first-user");
   }

   [PCT] public async Task building_an_exactly_once_endpoint_without_a_domain_database_fails_loud_naming_the_missing_declaration()
   {
      await using var host = EndpointHost.Production.Create(() => TestEnv.DIContainer.CreateTestingContainerBuilder(), MatrixBestEffortEnvironment.WithoutTopology());
      Invoking(() => host.RegisterEndpoint(new MissingDomainDatabaseEndpointDeclaration()))
         .Must().Throw<Exception>().Which.Message.Must().Contain("The endpoint declares no domain database");
   }

   class MissingDomainDatabaseEndpointDeclaration : ExactlyOnceEndpointDeclaration<MissingDomainDatabaseEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "TessagingWithoutADatabase";
      public static EndpointId Id { get; } = new(Guid.Parse("E1FFA46C-AF3E-4B5C-A389-C9CB816AE50F"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();
   }

   protected internal class GetUserTuery(string name) : Remotable.NonTransactional.Tueries.Tuery<UserResource>
   {
      public string Name { get; private set; } = name;
   }

   protected internal class UserResource(string name)
   {
      public string Name { get; private set; } = name;
   }

   protected internal class RegisterUserTypermediaTommand : Remotable.AtMostOnce.AtMostOnceTypermediaTommand<UserRegisteredConfirmationResource>
   {
      RegisterUserTypermediaTommand() {}

      public static RegisterUserTypermediaTommand Create(string name) => new()
                                                                         {
                                                                            Name = name,
                                                                            Id = TessageId.New()
                                                                         };

      public string Name { get; private init; } = "";
   }

   protected internal class UserRegisteredConfirmationResource(string name)
   {
      public string Name { get; } = name;
   }
}
