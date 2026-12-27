using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageBus;

namespace Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;

public abstract partial class EndpointHostTestBase
{
   protected class RemoteEndpointDeclaration : ExactlyOnceEndpointDeclaration<RemoteEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "Remote";
      public static EndpointId Id => new(Guid.Parse("E72924D3-5279-44B5-B20D-D682E537672B"));

      readonly EndpointHostTestBase _fixture;
      readonly bool _registerTommandHandler;
      readonly bool _subscribeToTevents;

      internal RemoteEndpointDeclaration(EndpointHostTestBase fixture, bool registerTommandHandler = true, bool subscribeToTevents = true)
      {
         _fixture = fixture;
         _registerTommandHandler = registerTommandHandler;
         _subscribeToTevents = subscribeToTevents;
      }

      //A tessage is marked failed at its first failure. The specifications in which this endpoint's exactly-once handlers throw
      //assert how the testing host reports a tessage that was marked failed, and none of them expects a later handling attempt to
      //succeed. Compze.Tessaging.Specifications specifies the retries themselves.
      protected override RetryPolicy? RetryPolicy => RetryPolicy.GiveUpAfter(TimeSpan.Zero);

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingTestTypeMappings();

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle)
      {
         if(!_registerTommandHandler) return;

         handle.ForTommand((RemoteExactlyOnceTommand _) => _fixture.RemoteExactlyOnceTommandHandlerThreadGate.AwaitPassThroughAsync());
      }

      protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle)
      {
         if(!_subscribeToTevents) return;

         handle.ForTevent((IPaymentTevent.Received _) => _fixture.RemoteExactlyOnceTeventHandlerThreadGate.AwaitPassThroughAsync())
               //Subscribes to the wrapper type of the publisher, and so receives the tevent with the wrapper with which the
               //Backend published it.
               .ForTevent((IShopTevent<IPaymentTevent> _) => _fixture.RemotePublisherConsciousTeventHandlerThreadGate.AwaitPassThroughAsync());
      }

      protected override void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle)
      {
         if(!_subscribeToTevents) return;

         handle.ForTevent((IPriceTevent.Quoted tevent) =>
         {
            _fixture.RemotelyReceivedBestEffortTevents.Enqueue(tevent);
            _fixture.RemoteBestEffortTeventHandlerThreadGate.AwaitPassThrough();
         });
      }

      //An observer doesn't participate in the transaction of the handlers above. An arriving tevent is enqueued for these
      //observers at once, before the handlers run, because its publisher has already committed it.
      protected override void ObserveTevents(ITeventObservationRegistrar observe)
      {
         if(!_subscribeToTevents) return;

         observe.ForTevent((IPaymentTevent.Received _) => _fixture.RemoteExactlyOnceTeventObserverThreadGate.AwaitPassThrough())
                .ForTevent((IPriceTevent.Quoted _) => _fixture.RemoteBestEffortTeventObserverThreadGate.AwaitPassThrough());
      }
   }
}
