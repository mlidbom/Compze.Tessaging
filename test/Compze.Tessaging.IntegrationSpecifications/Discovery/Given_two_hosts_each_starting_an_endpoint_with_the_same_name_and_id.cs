using Compze.Tessaging.Endpoints;
using Compze.DbPool;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Endpoints.Exceptions;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Sql;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Discovery;

public abstract class Given_two_hosts_each_starting_an_endpoint_with_the_same_name_and_id : UniversalTestBase
{
   readonly IDependencyInjectionContainer _rootContainer;
   readonly TestingEndpointHost _firstHost;
   readonly ExactlyOnceEndpoint _runningEndpoint;

   protected Given_two_hosts_each_starting_an_endpoint_with_the_same_name_and_id()
   {
      //One root container shared by both hosts: the database pool lives in it, so both endpoints' declarations resolve the
      //endpoint id's connection string to the one domain database the lock is contested in - the host-rebuild idiom's setup.
      _rootContainer = TestEnv.DIContainer.CreateTestingContainerBuilder()
                              ._mutate(it => it.Registrar.RegisterMatrixDbPoolIfNeeded())
                              .Build();
      _firstHost = MatrixEndpointHost.Create(_rootContainer);
      _runningEndpoint = RegisterContestedEndpoint(_firstHost);
   }

   static ExactlyOnceEndpoint RegisterContestedEndpoint(TestingEndpointHost host) =>
      host.RegisterEndpoint(new ContestedEndpointDeclaration());

   class ContestedEndpointDeclaration : ExactlyOnceEndpointDeclaration<ContestedEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "Contested";
      public static EndpointId Id => new(Guid.Parse("7D4B2E19-8A6C-4F53-9B07-E12A85C4D3F6"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();
   }

   protected override async Task InitializeAsyncInternal() => await _firstHost.StartAsync();

   protected override async Task DisposeAsyncInternal()
   {
      await _firstHost.DisposeAsync();
      await _rootContainer.DisposeAsync();
   }

   public class when_the_second_host_starts : Given_two_hosts_each_starting_an_endpoint_with_the_same_name_and_id
   {
      readonly TestingEndpointHost _secondHost;
      Exception _rejection = null!;

      public when_the_second_host_starts()
      {
         _secondHost = MatrixEndpointHost.Create(_rootContainer);
         RegisterContestedEndpoint(_secondHost);
      }

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         var startFailure = (await InvokingAsync(async () => await _secondHost.StartAsync()).Must().ThrowAsync<AggregateException>()).Which;
         _rejection = startFailure.Flatten().InnerExceptions.Single();
      }

      protected override async Task DisposeAsyncInternal()
      {
         await _secondHost.DisposeAsync();
         await base.DisposeAsyncInternal();
      }

      string DomainDatabase => _rootContainer.RootResolver.Resolve<IDbPool>().GetDatabase(ContestedEndpointDeclaration.Id.ToString()).GetDatabaseDescription();

      [PCT] public void its_start_fails_with_an_EndpointAlreadyRunningInAnotherProcessException() =>
         _rejection.Must().BeAssignableTo<EndpointAlreadyRunningInAnotherProcessException>();

      [PCT] public void the_rejection_says_the_endpoint_named_is_already_running_in_another_process() =>
         _rejection.Message.Must().Contain($"Endpoint '{ContestedEndpointDeclaration.Name}' ({ContestedEndpointDeclaration.Id}) is already running in another process");

      [PCT] public void the_rejection_names_the_domain_database_holding_the_endpoints_process_lock_and_its_server_as_a_connection_to_it_names_them() =>
         _rejection.Message.Must().Contain($"its process lock in the domain database {DomainDatabase} is held for running the endpoint");

      [PCT] public void the_rejection_names_the_live_holder_its_process_its_machine_and_since_when() =>
         _rejection.Message.Must().Contain($"held for running the endpoint {ContestedEndpointDeclaration.Name}, by process {Environment.ProcessId}")
                 .Contain($"on {Environment.MachineName}, since");

      [PCT] public void the_running_endpoint_runs_on() => _runningEndpoint.IsRunning.Must().BeTrue();

      public class and_the_second_host_is_then_disposed : when_the_second_host_starts
      {
         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            await _secondHost.DisposeAsync();
         }

         [PCT] public void the_running_endpoint_runs_on_undisturbed() => _runningEndpoint.IsRunning.Must().BeTrue();
      }
   }
}
