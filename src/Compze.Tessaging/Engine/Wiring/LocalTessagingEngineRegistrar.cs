using Compze.Tessaging.Engine._private;
using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging._private.TessagesInFlight;
using Compze.Tessaging.TessageBus._private;
using Compze.Tessaging.Typermedia._private;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging.Engine.Wiring;

///<summary>Registers a LocalTessagingEngine in a container, for an application that uses tessages only within one<br/>
/// process, without endpoints.</summary>
public static class LocalTessagingEngineRegistrar
{
   ///<summary>Registers a LocalTessagingEngine with the handlers and observers that <paramref name="build"/><br/>
   /// registers. A container can have only one.</summary>
   ///<remarks>
   /// <para>It registers <see cref="IUnitOfWorkTeventPublisher"/> and <see cref="IIndependentTeventPublisher"/>,<br/>
   /// which publish tevents, <see cref="ILocalTypermediaNavigatorSession"/> and<br/>
   /// <see cref="IIndependentLocalTypermediaNavigator"/>, which execute strictly local tueries and tommands,<br/>
   /// <see cref="IDynamicTeventObservers"/>, and <see cref="ILocalTessagingEngine"/>.</para>
   /// <para>Stop the engine with <see cref="ILocalTessagingEngine.StopAsync"/> before you dispose the container.</para>
   ///</remarks>
   public static IComponentRegistrar LocalTessagingEngine(this IComponentRegistrar @this, Action<ILocalTessagingEngineBuilder> build)
   {
      State.Assert(!@this.IsRegistered<TessageHandlerMap>(),
                   () => "This container already composes its LocalTessagingEngine — exactly one engine per container. Declare everything in the one composition block instead of composing a second engine.");

      var engineBuilder = new LocalTessagingEngineBuilder();
      build(engineBuilder);

      //A plain container has no testing host to await its at-rest, so the engine's observation bookkeeping reports to the null device.
      @this.RegisterLocalTessagingEngineCore(engineBuilder.HandlerRegistrations, new NullOpTessagesInFlightTracker());
      @this.Register(Singleton.For<TessageHandlerMap>().CreatedBy((TessageHandlerRegistrations registrations, ITypeMap typeMap, IDependencyInjectionContainer container) => BuildCheckedHandlerMap(registrations, typeMap, container)),
                     Singleton.For<ILocalTessagingEngine>().CreatedBy((LocalTessagingEngine engine) => engine));
      return @this.UnitOfWorkTeventPublisher()
                  .IndependentTeventPublisher()
                  .LocalTypermediaNavigatorSession()
                  .IndependentLocalTypermediaNavigator();
   }

   static TessageHandlerMap BuildCheckedHandlerMap(TessageHandlerRegistrations registrations, ITypeMap typeMap, IDependencyInjectionContainer container)
   {
      var handlerMap = registrations.BuildHandlerMap(typeMap);
      handlerMap.AssertContainerSuppliesHandlerDependencies(container);
      return handlerMap;
   }
}
