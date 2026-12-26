using Compze.DependencyInjection.Abstractions;

namespace Compze.Tessaging.Administration;

///<summary>Registers observers of the tevents that an endpoint publishes about itself<br/>
/// (<see cref="IAdministrationTevent"/>).</summary>
///<remarks>
/// <para>Each observer gets its tevents one at a time, in the order they were published, on another thread than<br/>
/// the publisher's. Each call has a new scope, without a transaction.</para>
/// <para>The queue of an observer has a limited size. Tevents that do not fit are dropped, and observers of<br/>
/// <see cref="IAdministrationTeventsDropped"/> are notified.</para>
/// <para>If an observer throws, the call is not retried, and the observer continues with its next tevent. The<br/>
/// exception is logged, and thrown when the endpoint is disposed.</para>
///</remarks>
public interface IAdministrationTeventObservationRegistrar
{
   ///<summary>Registers an observer of the tevents compatible with <typeparamref name="TAdministrationTevent"/>.<br/>
   /// An observer of <see cref="ITessageMarkedFailed{TTessage}"/> of an interface gets the failures of all<br/>
   /// tessages that implement the interface.</summary>
   IAdministrationTeventObservationRegistrar ForTevent<TAdministrationTevent>(Func<TAdministrationTevent, IScopeResolver, Task> observer)
      where TAdministrationTevent : IAdministrationTevent;
}
