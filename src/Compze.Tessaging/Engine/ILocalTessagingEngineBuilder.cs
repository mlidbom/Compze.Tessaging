using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Engine.Wiring;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Typermedia;

namespace Compze.Tessaging.Engine;

///<summary>Registers the tessage handlers and tevent observers of an endpoint, or of a container without endpoints<br/>
/// (<see cref="LocalTessagingEngineRegistrar.LocalTessagingEngine"/>). A method that takes one can register the<br/>
/// same handlers for both, since an <see cref="EndpointBuilder"/> is one.</summary>
///<remarks>The registrars can be used only inside the callbacks that they are passed to. Handlers cannot be added<br/>
/// once the endpoint or the container is built. Observers can be created later, through<br/>
/// <see cref="IDynamicTeventObservers"/>.</remarks>
public interface ILocalTessagingEngineBuilder
{
   ///<summary>Registers handlers of tevents and exactly-once tommands.</summary>
   ILocalTessagingEngineBuilder RegisterTessageBusHandlers(Action<ITessageBusHandlerRegistrar> register);

   ///<summary>Registers handlers of tueries and typermedia tommands.</summary>
   ILocalTessagingEngineBuilder RegisterTypermediaHandlers(Action<ITypermediaHandlerRegistrar> register);

   ///<summary>Registers observers of committed tevents, which run outside any transaction. See<br/>
   /// <see cref="ITeventObservationRegistrar"/>.</summary>
   ILocalTessagingEngineBuilder ObserveTevents(Action<ITeventObservationRegistrar> observe);
}
