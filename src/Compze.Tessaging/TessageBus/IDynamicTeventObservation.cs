using Compze.Tessaging.Engine;

namespace Compze.Tessaging.TessageBus;

///<summary>The observers that a call of <see cref="IDynamicTeventObservers.ObserveTevents"/> created. They observe<br/>
/// until they are ended, by disposing this or with <see cref="EndAsync"/>.</summary>
///<remarks>Ending the observers drops the tevents that are queued for them. Ending them again does nothing.<br/>
/// Disposing does not wait for a call that is in progress, which can end later. So a view can dispose its<br/>
/// observers on its UI thread, also from inside an observer's call. <see cref="EndAsync"/> waits for the call.</remarks>
public interface IDynamicTeventObservation : IDisposable
{
   ///<summary>Ends the observers, and waits until no call of theirs is in progress. Use it for observers that<br/>
   /// publish, before you stop the engine or the endpoint: once the stop has begun, their publications are<br/>
   /// rejected.</summary>
   ///<remarks>The task completes on the thread on which the observers' last call ends, so a caller may block on<br/>
   /// it.</remarks>
   ///<param name="cancellationToken">Cancels the wait. The observers have ended, but a call that is in progress<br/>
   /// continues.</param>
   ///<exception cref="InvalidOperationException">The method was called from inside a call of one of these<br/>
   /// observers, which it would wait for.</exception>
   Task EndAsync(CancellationToken cancellationToken = default);
}
