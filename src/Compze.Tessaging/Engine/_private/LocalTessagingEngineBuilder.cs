using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging.TessageBus._private;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Typermedia._private;
using Compze.Tessaging.Typermedia;

namespace Compze.Tessaging.Engine._private;

sealed class LocalTessagingEngineBuilder : ILocalTessagingEngineBuilder
{
   internal TessageHandlerRegistrations HandlerRegistrations { get; } = new();

   public ILocalTessagingEngineBuilder RegisterTessageBusHandlers(Action<ITessageBusHandlerRegistrar> register)
   {
      HandlerRegistrar.RunCallback<TessageBusHandlerRegistrar>(new(HandlerRegistrations), register);
      return this;
   }

   public ILocalTessagingEngineBuilder RegisterTypermediaHandlers(Action<ITypermediaHandlerRegistrar> register)
   {
      HandlerRegistrar.RunCallback<TypermediaHandlerRegistrar>(new(HandlerRegistrations), register);
      return this;
   }

   public ILocalTessagingEngineBuilder ObserveTevents(Action<ITeventObservationRegistrar> observe)
   {
      HandlerRegistrar.RunCallback<TeventObservationRegistrar>(new(HandlerRegistrations.AddTeventObserver), observe);
      return this;
   }
}
