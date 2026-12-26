using Compze.Tests.Infrastructure.Matrix;
using Compze.Tessaging.Endpoints;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageBus._private;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._internal.Transport;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;
using Compze.TypeIdentifiers;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications;

public class Given_a_domain_database_storing_an_admitted_but_unhandled_inbox_tessage : UniversalTestBase
{
   static readonly EndpointId CrashedSenderId = new(Guid.Parse("A93F5B27-1E60-4D84-B7C2-08D4F6E39A15"));

   readonly TestingEndpointHost _host;
   readonly ExactlyOnceEndpoint _restartedEndpoint;
   readonly IThreadGate _tommandHandlerThreadGate = IThreadGate.NewOpen(WaitTimeout.Seconds(30), "TommandHandlerThreadGate");

   public Given_a_domain_database_storing_an_admitted_but_unhandled_inbox_tessage()
   {
      _host = MatrixEndpointHost.Create();
      _restartedEndpoint = _host.RegisterEndpoint(new RestartedEndpointDeclaration(this));
   }

   class RestartedEndpointDeclaration : ExactlyOnceEndpointDeclaration<RestartedEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "Reborn";
      public static EndpointId Id => new(Guid.Parse("6D24C9E1-8B75-4A02-9F38-52E7A1D40B96"));

      readonly Given_a_domain_database_storing_an_admitted_but_unhandled_inbox_tessage _specification;
      internal RestartedEndpointDeclaration(Given_a_domain_database_storing_an_admitted_but_unhandled_inbox_tessage specification) => _specification = specification;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand((PreCrashTommand _) => _specification._tommandHandlerThreadGate.AwaitPassThroughAsync());
   }

   //The crash is simulated through the inbox's SQL layer. The tessage is admitted exactly as an arriving delivery is:
   //acknowledged to its sender and registered as UnHandled. Then no handler runs. A process that is killed after the admission
   //and before the handler's commit leaves exactly the same state.
   protected override async Task InitializeAsyncInternal()
   {
      var inbox = _restartedEndpoint.ServiceLocator.Resolve<ITessagingSqlLayer.IInboxSqlLayer>();
      await inbox.InitAsync();

      var tommand = new PreCrashTommand();
      var serializedTommand = _restartedEndpoint.ServiceLocator.Resolve<TessagingSerializer>().SerializeTessage(tommand);
      var tommandTypeId = _restartedEndpoint.ServiceLocator.Resolve<ITypeMap>().GetId(tommand.GetType());

      var position = new DeliveryStreamPosition(CrashedSenderId, sequenceNumber: 1, predecessorSequenceNumber: 0);
      var batch = new InboxBatch([(tommand.Id, tommandTypeId, serializedTommand, position)]);
      (await inbox.AdmitAsync(batch)).NewTessages.Must().Be(1);
   }

   protected override async Task DisposeAsyncInternal() => await _host.DisposeAsync();

   [PCT] public async Task the_endpoints_recovery_scan_runs_the_tessages_handler_on_start()
   {
      await _host.StartAsync();
      await _tommandHandlerThreadGate.AwaitPassedThroughCountEqualToAsync(1, timeout: WaitTimeout.Seconds(15));
   }
}

public class PreCrashTommand : Remotable.ExactlyOnce.Tommand;
