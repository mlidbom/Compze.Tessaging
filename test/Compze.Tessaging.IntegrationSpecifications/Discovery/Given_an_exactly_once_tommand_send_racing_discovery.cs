using Compze.Tessaging.Endpoints;
using Compze.DependencyInjection;
using Compze.Must;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Internals.Testing;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.IntegrationSpecifications.Readiness;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Discovery;

public class Given_an_exactly_once_tommand_send_racing_discovery : UniversalTestBase
{
   TestingEndpointHost _host = null!;
   ExactlyOnceEndpoint _senderEndpoint = null!;
   IDependencyInjectionContainer? _rootContainer;
   readonly IThreadGate _lateHandlerThreadGate = IThreadGate.NewOpen(WaitTimeout.Seconds(30), "LateHandlerThreadGate");
   readonly IThreadGate _retiredPeerThreadGate = IThreadGate.NewOpen(WaitTimeout.Seconds(30), "RetiredPeerThreadGate");

   protected override async Task InitializeAsyncInternal()
   {
      CreateHostWithSender();
      await _host.StartAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _host.DisposeAsync();
      if(_rootContainer != null)
      {
         await _rootContainer.DisposeAsync();
         _rootContainer = null;
      }
   }

   [PCT] public async Task A_send_before_the_handling_endpoint_was_ever_discovered_waits_binds_on_first_contact_and_is_delivered()
   {
      //The send starts before any endpoint that handles the type has been discovered. The handling endpoint does not even exist
      //yet.
      var sendTask = _senderEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new LateEndpointExactlyOnceTommand());

      await StartLateHandlerEndpointAsync();

      await sendTask;
      await _lateHandlerThreadGate.AwaitPassedThroughCountEqualToAsync(1, timeout: WaitTimeout.Seconds(15));
   }

   [PCT] public async Task A_send_while_several_known_peers_advertise_the_type_and_none_is_live_binds_to_the_one_that_connects_and_is_delivered()
   {
      //The sender discovered the two peers in separate host generations. Both known peers advertise the same type.
      await DiscoverHandlerInSeparateHostAsync(new RetiredPeerEndpointDeclaration(_retiredPeerThreadGate));
      await DiscoverHandlerInSeparateHostAsync(new LateHandlerEndpointDeclaration(_lateHandlerThreadGate));
      //In this host generation, neither of them is live. Nothing shows which one is current, so the send waits instead of binding
      //to an arbitrary one.
      await RestartHostWithSenderOnlyAsync();

      var sendTask = _senderEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new LateEndpointExactlyOnceTommand());

      //One of the known handlers connects. A live endpoint is current by definition, so the send binds to it, and the retired
      //peer's stream never gets the tommand.
      await StartLateHandlerEndpointAsync();

      await sendTask;
      await _lateHandlerThreadGate.AwaitPassedThroughCountEqualToAsync(1, timeout: WaitTimeout.Seconds(15));
      _retiredPeerThreadGate.Passed.Must().Be(0);
   }

   void CreateHostWithSender()
   {
      //The host generations share the test's database pool through the root container. So the sender endpoint retains its
      //identity through every rebuild, and thereby its database and the peer advertisements stored in it.
      _rootContainer ??= TestEnv.DIContainer.CreateTestingContainerBuilder()
                                ._mutate(it => it.Registrar.RegisterMatrixDbPoolIfNeeded())
                                .Build();
      _host = MatrixEndpointHost.Create(_rootContainer);
      _senderEndpoint = _host.RegisterEndpoint(new SenderEndpointDeclaration());
   }

   async Task DiscoverHandlerInSeparateHostAsync(IExactlyOnceEndpointDeclaration handlerEndpoint)
   {
      await _host.DisposeAsync();
      CreateHostWithSender();
      _host.RegisterEndpoint(handlerEndpoint);
      await _host.StartAsync();
      await _host.AwaitEndpointsHaveDiscoveredEachOtherAsync();
   }

   async Task RestartHostWithSenderOnlyAsync()
   {
      await _host.DisposeAsync();
      CreateHostWithSender();
      await _host.StartAsync();
   }

   async Task StartLateHandlerEndpointAsync()
   {
      var lateHandlerEndpoint = _host.RegisterEndpoint(new LateHandlerEndpointDeclaration(_lateHandlerThreadGate));
      await lateHandlerEndpoint.StartAsync();
   }

   class SenderEndpointDeclaration : ExactlyOnceEndpointDeclaration<SenderEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "Sender";
      public static EndpointId Id => new(Guid.Parse("F1A83D57-2B96-4E40-8C15-7D3E90B62A84"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();
   }

   abstract class TommandHandlingEndpointDeclaration<TIdentity> : ExactlyOnceEndpointDeclaration<TIdentity> where TIdentity : IEndpointIdentity
   {
      readonly IThreadGate _handlerGate;
      protected TommandHandlingEndpointDeclaration(IThreadGate handlerGate) => _handlerGate = handlerGate;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand((LateEndpointExactlyOnceTommand _) => _handlerGate.AwaitPassThroughAsync());
   }

   class RetiredPeerEndpointDeclaration : TommandHandlingEndpointDeclaration<RetiredPeerEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "RetiredPeer";
      public static EndpointId Id => new(Guid.Parse("9E60B3A8-4C27-4D91-B7F5-2A85D1E04C36"));

      internal RetiredPeerEndpointDeclaration(IThreadGate handlerGate) : base(handlerGate) {}
   }

   class LateHandlerEndpointDeclaration : TommandHandlingEndpointDeclaration<LateHandlerEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "LateHandler";
      public static EndpointId Id => new(Guid.Parse("58C2E9B4-71D0-4F36-A5E8-9B14F7C3D620"));

      internal LateHandlerEndpointDeclaration(IThreadGate handlerGate) : base(handlerGate) {}
   }
}
