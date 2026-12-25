using Compze.Tessaging.Engine.Wiring;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageBus._private;
using Compze.TypeIdentifiers;
using Compze.TypeIdentifiers.DependencyInjection;

namespace Compze.Tessaging.Engine._private;

static class LocalTessagingEngineCoreRegistrar
{
   internal static IComponentRegistrar RegisterLocalTessagingEngineCore(this IComponentRegistrar registrar, TessageHandlerRegistrations handlerRegistrations, ITessagesInFlightTracker tessagesInFlightTracker)
   {
      //The handler map is built over the tessage type hierarchy, and the tessages it routes carry entity ids in their payloads.
      return registrar
            .RegisterTypeMap()
            .Register(Singleton.For<TessageHandlerRegistrations>().Instance(handlerRegistrations),
                      Singleton.For<TessageHandlerExecutor>().CreatedBy((TessageHandlerMap handlerMap, IScopeFactory scopeFactory) => new TessageHandlerExecutor(handlerMap, scopeFactory)),
                      Singleton.For<ITessagesInFlightTracker>().Instance(tessagesInFlightTracker),
                      Singleton.For<IDynamicTeventObservers>().CreatedBy((TeventObservationDispatcher observationDispatcher) => new DynamicTeventObservers(observationDispatcher)))
            .Register(LocalTessagingEngine.RegisterWith)
            .TaskRunner()
            .Register(FatalFailures.RegisterWith)
            .BackgroundExceptionReporter();
   }
}
