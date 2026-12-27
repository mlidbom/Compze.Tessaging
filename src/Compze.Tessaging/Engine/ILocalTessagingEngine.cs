using Compze.Tessaging.Engine.Wiring;

namespace Compze.Tessaging.Engine;

///<summary>Stops the LocalTessagingEngine of a container without endpoints, or waits for its observers. Resolve it<br/>
/// from the container. Registered by <see cref="LocalTessagingEngineRegistrar.LocalTessagingEngine"/>. An<br/>
/// endpoint's container does not have it: stopping the endpoint stops its engine.</summary>
///<remarks>
/// <para>Stop the engine before you dispose the container. If the engine has been used, disposing the container<br/>
/// first throws an <see cref="InvalidOperationException"/>, and drops the tevents still queued for observers. In<br/>
/// an application with a generic host, stop it in the <c>StopAsync</c> of a hosted service.</para>
/// <para>A failure in the engine itself, as opposed to one in a handler or an observer, stops the engine.<br/>
/// <see cref="Stopped"/> then faults with that failure.</para>
///</remarks>
public interface ILocalTessagingEngine
{
   ///<summary>Completes when the engine has stopped. Faults with the failure that stopped the engine, or with the<br/>
   /// failure of the stop itself.</summary>
   Task Stopped { get; }

   ///<summary>Stops the engine: it rejects units of work that begin to publish, waits for those that have already<br/>
   /// begun to do so, and then waits until all committed tevents have been observed. The engine cannot be started<br/>
   /// again. Calling this method again waits for the same stop.</summary>
   ///<remarks>
   /// <para>A rejected unit of work gets an <see cref="InvalidOperationException"/> when it publishes. That<br/>
   /// includes an observer that publishes while the stop waits for the observers. End a dynamic observer that<br/>
   /// publishes with <see cref="TessageBus.IDynamicTeventObservation.EndAsync"/> before you stop the engine.</para>
   /// <para>After 30 seconds the stop is forced. If it is still waiting five seconds after that, this method<br/>
   /// throws a <see cref="TimeoutException"/>, which names the observers that are still running. The stop continues,<br/>
   /// and <see cref="Stopped"/> then faults with the same exception.</para>
   ///</remarks>
   ///<param name="cancellationToken">Forces the stop at once, instead of after 30 seconds. It does not cancel the<br/>
   /// stop.</param>
   ///<exception cref="TimeoutException">The stop was still waiting five seconds after it was forced.</exception>
   ///<exception cref="InvalidOperationException">The method was called in a unit of work that has published<br/>
   /// through the engine, which the stop would wait for. The engine is still running.</exception>
   Task StopAsync(CancellationToken cancellationToken = default);

   ///<summary>Waits until all committed tevents have been observed, including those that observers publish<br/>
   /// during the wait. The engine keeps running. Use it in tests, or in a batch job that must wait for the<br/>
   /// observers before it continues.</summary>
   ///<remarks>The wait may or may not include a tevent that other code commits during the wait. So call it when<br/>
   /// nothing but the observers can publish. It throws a<br/>
   /// <see cref="Compze.Threading.Exceptions.ConditionWaitTimeoutException"/> if the tevents queued for an<br/>
   /// observer have not been observed within 30 seconds. If a failure in the engine itself has stopped the engine,<br/>
   /// it throws that failure.</remarks>
   ///<param name="cancellationToken">Cancels the wait. The observers continue.</param>
   ///<exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled during the<br/>
   /// wait.</exception>
   Task AwaitNoTessagesInFlightAsync(CancellationToken cancellationToken = default);
}
