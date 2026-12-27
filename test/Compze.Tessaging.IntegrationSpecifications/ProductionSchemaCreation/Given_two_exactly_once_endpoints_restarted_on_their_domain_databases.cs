using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;
using Compze.Sql.Testing;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.ProductionSchemaCreation;

public class Given_two_exactly_once_endpoints_restarted_on_their_domain_databases : UniversalTestBase
{
   readonly IDependencyInjectionContainer _rootContainer = TestEnv.DIContainer.CreateTestingContainerBuilder()
                                                                   ._mutate(it => it.Registrar.RegisterMatrixDbPoolIfNeeded(TestDatabaseSchemas.CreatedByUsers))
                                                                   .Build();

   readonly IThreadGate _secondHandlerGate = IThreadGate.NewOpen(WaitTimeout.Seconds(30), "SecondHandler");
   readonly IThreadGate _firstReplyHandlerGate = IThreadGate.NewOpen(WaitTimeout.Seconds(30), "FirstReplyHandler");
   TestingEndpointHost _host = null!;
   ExactlyOnceEndpoint _firstEndpoint = null!;
   ExactlyOnceEndpoint _secondEndpoint = null!;

   protected override async Task InitializeAsyncInternal()
   {
      await StartHostAsync();
      await _firstEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new SecondEndpointTommand());
      await _secondHandlerGate.AwaitPassedThroughCountEqualToAsync(1, timeout: WaitTimeout.Seconds(15));
      await _host.DisposeAsync();

      await StartHostAsync();
   }

   async Task StartHostAsync()
   {
      _host = MatrixEndpointHost.Create(_rootContainer);
      _firstEndpoint = _host.RegisterEndpoint(new FirstEndpointDeclaration(_firstReplyHandlerGate));
      _secondEndpoint = _host.RegisterEndpoint(new SecondEndpointDeclaration(_secondHandlerGate));
      await _host.StartAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _host.DisposeAsync();
      await _rootContainer.DisposeAsync();
   }

   [PCT] public async Task a_tommand_the_first_sends_the_second_is_handled_there_and_the_reply_comes_back()
   {
      await _firstEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new SecondEndpointTommand());
      await _secondHandlerGate.AwaitPassedThroughCountEqualToAsync(2, timeout: WaitTimeout.Seconds(15));

      await _secondEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new FirstEndpointReplyTommand());
      await _firstReplyHandlerGate.AwaitPassedThroughCountEqualToAsync(1, timeout: WaitTimeout.Seconds(15));
   }

   class FirstEndpointDeclaration : ExactlyOnceEndpointDeclaration<FirstEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "First";
      public static EndpointId Id { get; } = new(Guid.Parse("8D032181-64B1-45A7-8802-679D5A0551F1"));

      readonly IThreadGate _replyHandlerGate;
      internal FirstEndpointDeclaration(IThreadGate replyHandlerGate) => _replyHandlerGate = replyHandlerGate;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand((FirstEndpointReplyTommand _) => _replyHandlerGate.AwaitPassThroughAsync());
   }

   class SecondEndpointDeclaration : ExactlyOnceEndpointDeclaration<SecondEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "Second";
      public static EndpointId Id { get; } = new(Guid.Parse("01956BBC-59F4-421C-A7C9-7D364F1404B7"));

      readonly IThreadGate _handlerGate;
      internal SecondEndpointDeclaration(IThreadGate handlerGate) => _handlerGate = handlerGate;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand((SecondEndpointTommand _) => _handlerGate.AwaitPassThroughAsync());
   }

   public class SecondEndpointTommand : Remotable.ExactlyOnce.Tommand;

   public class FirstEndpointReplyTommand : Remotable.ExactlyOnce.Tommand;
}
