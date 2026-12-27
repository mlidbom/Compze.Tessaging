using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Typermedia;

namespace Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;

public abstract partial class EndpointHostTestBase
{
   protected class BackendEndpointDeclaration : ExactlyOnceEndpointDeclaration<BackendEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "Backend";
      public static EndpointId Id => new(Guid.Parse("DDD0A67C-D2A2-4197-9AF8-38B6AEDF8FA6"));

      readonly EndpointHostTestBase _fixture;
      internal BackendEndpointDeclaration(EndpointHostTestBase fixture) => _fixture = fixture;

      //Deliberately short. Every send that these specifications expect to succeed binds at once, because there is a live handler
      //or only one known handler. So the only sends that wait are those that check the handler-availability timeout, and with the
      //default they would wait for 30 seconds. Specifications in which a wait must succeed declare their own endpoints with a
      //longer timeout.
      protected override TimeSpan? HandlerAvailabilityTimeout => TimeSpan.FromMilliseconds(500);

      //A tessage is marked failed at its first failure. The specifications in which this endpoint's exactly-once handlers throw
      //assert how the testing host reports a tessage that was marked failed, and none of them expects a later handling attempt to
      //succeed. Compze.Tessaging.Specifications specifies the retries themselves.
      protected override RetryPolicy? RetryPolicy => RetryPolicy.GiveUpAfter(TimeSpan.Zero);

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingTestTypeMappings();

      //The handlers that the endpoint's inbox runs wait at their gates asynchronously, so a closed gate blocks no thread.
      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand((SampleExactlyOnceTommand _) => _fixture.BackendExactlyOnceTommandHandlerThreadGate.AwaitPassThroughAsync());

      protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle) => handle
         .ForTevent((IPaymentTevent.Received _) => _fixture.BackendExactlyOnceTeventHandlerThreadGate.AwaitPassThroughAsync());

      protected override void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle) => handle
         .ForTevent((IPriceTevent.Quoted _) => _fixture.BackendBestEffortTeventHandlerThreadGate.AwaitPassThrough());

      protected override void RegisterTypermediaTommandHandlers(ITypermediaTommandHandlerRegistrar handle) => handle
         .ForTommand(async (ReceivePaymentTommand _, IUnitOfWorkTeventPublisher publisher) =>
          {
             await _fixture.ReceivePaymentTommandHandlerThreadGate.AwaitPassThroughAsync();
             await publisher.PublishAsync(new ShopTevent<SampleExactlyOnceTevent>(new SampleExactlyOnceTevent()));
          })
         .ForTommand((SampleAtMostOnceTypermediaTommandWithResult _) =>
          {
             _fixture.TommandHandlerWithResultThreadGate.AwaitPassThrough();
             return new SampleTommandResult();
          });

      //Tueries wait at a closed gate without blocking a thread per tuery.
      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle
         .ForTuery(async (SampleTuery _) =>
          {
             await _fixture.TueryHandlerThreadGate.AwaitPassThroughAsync();
             return new SampleTueryResult();
          });

      //An observer doesn't participate in the publisher's transaction. The Backend's own tevents are enqueued for this observer
      //when the unit of work that published them commits, and it runs on another thread.
      protected override void ObserveTevents(ITeventObservationRegistrar observe) => observe
         .ForTevent((IPaymentTevent.Received _) => _fixture.BackendExactlyOnceTeventObserverThreadGate.AwaitPassThrough());
   }
}
