using Compze.Tessaging.Endpoints;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Endpoints.Exceptions;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Readiness;

public class Given_an_endpoint_awaiting_readiness : UniversalTestBase
{
   readonly TestingEndpointHost _host;
   readonly ExactlyOnceEndpoint _awaitingEndpoint;

   public Given_an_endpoint_awaiting_readiness()
   {
      _host = MatrixEndpointHost.Create();
      _awaitingEndpoint = _host.RegisterEndpoint(new AwaitingEndpointDeclaration());
   }

   class AwaitingEndpointDeclaration : ExactlyOnceEndpointDeclaration<AwaitingEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "Awaiting";
      public static EndpointId Id => new(Guid.Parse("C5D91E37-8A46-4B02-9F58-1E74A6C0D823"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      //The endpoint registers handlers for both types checked for readiness.
      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand((SampleExactlyOnceTommand _) => Task.CompletedTask);

      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle
         .ForTuery((SampleTuery _) => new SampleTueryResult());
   }

   class LateHandlerEndpointDeclaration : ExactlyOnceEndpointDeclaration<LateHandlerEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "LateHandler";
      public static EndpointId Id => new(Guid.Parse("7B30F8C2-46D5-4E19-A8B7-5C92E1D46F30"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireIntegrationSpecificationTypeMappings();

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand((LateEndpointExactlyOnceTommand _) => Task.CompletedTask);

      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle
         .ForTuery((LateEndpointTuery _) => new SampleTueryResult());
   }

   protected override async Task InitializeAsyncInternal() => await _host.StartAsync();

   protected override async Task DisposeAsyncInternal() => await _host.DisposeAsync();

   [PCT] public async Task readiness_awaited_before_the_serving_endpoint_exists_completes_when_it_is_discovered()
   {
      //The wait starts before any endpoint that handles either type has been discovered. The serving endpoint does not even exist
      //yet.
      var readinessTask = _awaitingEndpoint.AwaitReadinessAsync(
         ReadinessTypes.From(typeof(LateEndpointExactlyOnceTommand), typeof(LateEndpointTuery)));

      await StartLateHandlerEndpointAsync();

      await readinessTask;
   }

   [PCT] public async Task readiness_for_types_in_the_endpoints_own_handler_map_completes_without_any_other_endpoint() =>
      //The short timeout would expire if readiness ignored the endpoint's own handler map.
      await _awaitingEndpoint.AwaitReadinessAsync(ReadinessTypes.From(typeof(SampleExactlyOnceTommand), typeof(SampleTuery)), timeout: TimeSpan.FromMilliseconds(100));

   [PCT] public async Task readiness_timeout_throws_naming_every_type_still_unavailable()
   {
      var message = (await InvokingAsync(() => _awaitingEndpoint.AwaitReadinessAsync(
                        ReadinessTypes.From(typeof(LateEndpointExactlyOnceTommand), typeof(LateEndpointTuery)),
                        timeout: TimeSpan.FromMilliseconds(100)))
                    .Must().ThrowAsync<EndpointNotReadyException>()).Which.Message;

      message.Must().Contain(nameof(LateEndpointExactlyOnceTommand));
      message.Must().Contain(nameof(LateEndpointTuery));
      message.Must().Contain("no endpoint that this endpoint has discovered handles it");
   }

   [PCT] public async Task readiness_that_waits_for_a_tommands_handler_fails_when_the_endpoint_stops_without_waiting_out_its_timeout() =>
      await AssertStopEndsReadinessWaitAsync(typeof(LateEndpointExactlyOnceTommand));

   [PCT] public async Task readiness_that_waits_for_a_tueries_handler_fails_when_the_endpoint_stops_without_waiting_out_its_timeout() =>
      await AssertStopEndsReadinessWaitAsync(typeof(LateEndpointTuery));

   async Task AssertStopEndsReadinessWaitAsync(Type awaitedType)
   {
      var readinessTask = _awaitingEndpoint.AwaitReadinessAsync(ReadinessTypes.From(awaitedType), timeout: TimeSpan.FromHours(1));

      await _awaitingEndpoint.StopAsync();

      await InvokingAsync(() => readinessTask.WaitAsync(TimeSpan.FromSeconds(30))).Must().ThrowAsync<InvalidOperationException>();
   }

   async Task StartLateHandlerEndpointAsync()
   {
      var lateHandlerEndpoint = _host.RegisterEndpoint(new LateHandlerEndpointDeclaration());
      await lateHandlerEndpoint.StartAsync();
   }
}

public class LateEndpointTuery : Remotable.NonTransactional.Tueries.Tuery<SampleTueryResult>;
