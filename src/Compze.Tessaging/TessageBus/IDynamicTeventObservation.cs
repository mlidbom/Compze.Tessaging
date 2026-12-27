using Compze.Tessaging.Engine;

namespace Compze.Tessaging.TessageBus;

///<summary>The observers that a call of <see cref="IDynamicTeventObservers.ObserveTevents"/> created. They observe<br/>
/// until they are ended, by disposing this or with <see cref="EndAsync"/>.</summary>
///<remarks>Ending the observers drops the tevents that are queued for them. Ending them again does nothing.<br/>
/// Disposing does not wait for a call that is in progress, which can end later. So a view can dispose its<br/>
/// observers on its UI thread, also from inside an observer's call. <see cref="EndAsync"/> waits for the call.</remarks>
public interface IDynamicTeventObservation : IDisposable
{
   ///<summary>Ends the observers, and waits for the observer calls that are in progress to complete. Call it for<br/>
   /// observers that publish, before you stop the engine or the endpoint: once the stop has begun, their<br/>
   /// publications are rejected.</summary>
   ///<remarks>The returned task completes on the thread on which the last observer call ends, so a caller may block<br/>
   /// on the task.</remarks>
   ///<param name="cancellationToken">Cancels the wait. The observers have ended, but a call that is in progress<br/>
   /// continues.</param>
   ///<exception cref="InvalidOperationException">One of these observers called the method, which would then wait for<br/>
   /// the call that it was made from.</exception>
   Task EndAsync(CancellationToken cancellationToken = default);
}
