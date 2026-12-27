using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Engine.HandlerRegistration._private;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus;

///<summary>Registers observers of tevents. An observer runs after the unit of work that published the tevent has<br/>
/// committed, outside any transaction. Its failure does not affect the publisher. Can be used only until the<br/>
/// callback it is passed to returns.</summary>
///<remarks>
/// <para>Each observer gets its tevents one at a time, in the order they were committed, on another thread than<br/>
/// the publisher's. Each call has a new scope. If an observer throws, the call is not retried, and the observer<br/>
/// continues with its next tevent. The exception is logged, and in an endpoint also thrown when the endpoint is<br/>
/// disposed.</para>
/// <para>In an endpoint, an observer of a type that is not remotable, such as <see cref="ITevent"/>, does not<br/>
/// subscribe the endpoint to other endpoints' tevents. It gets the tevents that the endpoint publishes, and<br/>
/// those that arrive from other endpoints because of another subscription.</para>
///</remarks>
public interface ITeventObservationRegistrar
{
   ///<summary>Registers an observer of the tevents compatible with <typeparamref name="TTevent"/>. It gets its<br/>
   /// next tevent when the returned task has completed.</summary>
   ITeventObservationRegistrar ForTevent<TTevent>(Func<TTevent, IScopeResolver, Task> observer) where TTevent : ITevent;

   ///<summary>Registers a synchronous observer of the tevents compatible with <typeparamref name="TTevent"/>.</summary>
   ITeventObservationRegistrar ForTevent<TTevent>(Action<TTevent, IScopeResolver> observer) where TTevent : ITevent;

   ///<summary>Registers an observer that is called once for each committed unit of work, with all the tevents<br/>
   /// compatible with <typeparamref name="TTevent"/> that it published, in order. The list is never empty. Use it<br/>
   /// when each call is costly, such as refreshing a view.</summary>
   ///<remarks>A tevent from another endpoint comes in a list of its own, even if other tevents were published in<br/>
   /// the same unit of work.</remarks>
   ITeventObservationRegistrar ForTeventsPerUnitOfWork<TTevent>(Func<IReadOnlyList<TTevent>, IScopeResolver, Task> observer) where TTevent : ITevent;

   ///<summary>Registers a synchronous observer that is called once for each committed unit of work.</summary>
   ///<inheritdoc cref="ForTeventsPerUnitOfWork{TTevent}(Func{IReadOnlyList{TTevent},IScopeResolver,Task})"/>
   ITeventObservationRegistrar ForTeventsPerUnitOfWork<TTevent>(Action<IReadOnlyList<TTevent>, IScopeResolver> observer) where TTevent : ITevent;

   internal ITeventObservationRegistrar Register(TeventObserverRegistration observer);
}
