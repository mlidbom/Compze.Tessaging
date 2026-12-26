using Compze.Tessaging.Engine;

namespace Compze.Tessaging.TessageBus;

///<summary>Creates tevent observers while the application runs, such as one for each open view. It is in the<br/>
/// container of every endpoint, and of every container with a LocalTessagingEngine.</summary>
///<remarks>
/// <para>Such an observer behaves as one registered with<br/>
/// <see cref="ILocalTessagingEngineBuilder.ObserveTevents"/>, but exists only until it is ended. See<br/>
/// <see cref="ITeventObservationRegistrar"/>.</para>
/// <para>In an endpoint, a tevent type can be observed only if it is compatible with a type that the endpoint has<br/>
/// subscribed to with <see cref="Endpoints.EndpointBuilder.SubscribeForDynamicObservers{TTevent}"/>, even if only<br/>
/// this endpoint publishes it.</para>
///</remarks>
public interface IDynamicTeventObservers
{
   ///<summary>Creates the observers that <paramref name="observe"/> registers. They observe the tevents of every<br/>
   /// unit of work that commits after this method returns, and every tevent that arrives from another endpoint<br/>
   /// after that.</summary>
   ///<remarks>A tevent that is committed while this method runs may or may not be observed. But state that you<br/>
   /// read after this method has returned includes every change whose tevents the observers do not get.</remarks>
   ///<returns>The created observers. Dispose it, or call <see cref="IDynamicTeventObservation.EndAsync"/>, to end<br/>
   /// them.</returns>
   ///<exception cref="InvalidOperationException">The engine or endpoint has stopped, or the endpoint has not<br/>
   /// subscribed to a type that is observed.</exception>
   IDynamicTeventObservation ObserveTevents(Action<ITeventObservationRegistrar> observe);
}
