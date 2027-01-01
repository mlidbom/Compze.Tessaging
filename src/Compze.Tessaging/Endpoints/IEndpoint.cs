using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Endpoints.Exceptions;

namespace Compze.Tessaging.Endpoints;

///<summary>An endpoint: a part of an application that sends, receives and handles tessages, and has its own<br/>
/// dependency injection container. Declare one by inheriting<br/>
/// <see cref="ExactlyOnceEndpointDeclaration{TIdentity}"/> or<br/>
/// <see cref="BestEffort.BestEffortEndpointDeclaration{TIdentity}"/>.</summary>
///<remarks>
/// <para>Disposing an endpoint stops it, unless it has already stopped, and then disposes its container. Disposal<br/>
/// throws the failures that nothing else has reported, such as those of tevent observers. It does not throw a<br/>
/// failure again that <see cref="StopAsync"/> threw or <see cref="Stopped"/> reported. If the stop times out,<br/>
/// disposal throws the <see cref="TimeoutException"/>, and the endpoint releases its resources when the remaining<br/>
/// work has ended. Dispose it again to wait for that.</para>
/// <para>Only one instance of an exactly-once endpoint can run at a time. An instance that has started prevents<br/>
/// others from starting, also after it has stopped, until it is disposed or has handed the endpoint over<br/>
/// (<see cref="ExactlyOnceEndpointBuilder.EnableProcessHandover"/>).</para>
///</remarks>
public interface IEndpoint : IAsyncDisposable
{
   ///<summary>Resolves components from the endpoint's container, for application code that runs outside the<br/>
   /// endpoint's handlers.</summary>
   IRootResolver ServiceLocator { get; }

   ///<summary>Whether the endpoint both listens and sends.</summary>
   bool IsRunning { get; }

   ///<summary>Starts the endpoint: it begins to listen, announces its address, and then begins to send. The<br/>
   /// endpoint may not have discovered the endpoints it communicates with when the start completes. Use<br/>
   /// <see cref="AwaitReadinessAsync"/> to wait for them.</summary>
   ///<remarks>
   /// <para>If the start fails, or <paramref name="cancellationToken"/> is cancelled, the endpoint stops before<br/>
   /// this method throws. But a start that fails before it has claimed the endpoint, such as with an<br/>
   /// <see cref="EndpointAlreadyRunningInAnotherProcessException"/>, changes nothing, and you can call this method<br/>
   /// again.</para>
   /// <para>If something else stops the endpoint before the start has completed, this method throws without<br/>
   /// waiting for that stop, so the endpoint may still be stopping. This applies when <see cref="StopAsync"/> or<br/>
   /// <see cref="HandOverToSuccessorAsync"/> is called, when the endpoint is disposed, and when another process<br/>
   /// requests it. <see cref="Stopped"/> completes when the endpoint has stopped.</para>
   /// <para>An endpoint that has stopped cannot be started again: build a new one from its declaration.</para>
   /// <para>An exactly-once endpoint that declares <see cref="ExactlyOnceEndpointBuilder.EnableProcessHandover"/><br/>
   /// requests the endpoint from the process that runs it, and waits for it. If another process requests the<br/>
   /// endpoint before the start has completed, the endpoint hands itself over to that process.</para>
   ///</remarks>
   ///<param name="cancellationToken">Cancels the start, and stops the endpoint as a call of<br/>
   /// <see cref="StopAsync"/> with a cancelled token does.</param>
   ///<exception cref="InvalidOperationException">The method was called inside a transaction, or the endpoint is<br/>
   /// already running or has stopped. The call changed nothing.</exception>
   ///<exception cref="EndpointAlreadyRunningInAnotherProcessException">Another instance of this exactly-once<br/>
   /// endpoint is running.</exception>
   ///<exception cref="ObjectDisposedException">The endpoint has been disposed.</exception>
   ///<exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled, or the<br/>
   /// endpoint was stopped or disposed, before it had started.</exception>
   ///<exception cref="TimeoutException">The start was cancelled, and the endpoint still had work running five<br/>
   /// seconds later.</exception>
   Task StartAsync(CancellationToken cancellationToken = default);

   ///<summary>Completes when the endpoint has stopped. Faults with the failure that stopped the endpoint, or with<br/>
   /// the failure of the stop itself.</summary>
   ///<remarks>
   /// <para>An endpoint stops itself on a fatal failure, such as losing the database connection that holds its<br/>
   /// process lock. Disposing the endpoint does not throw that failure again. If work is still running five<br/>
   /// seconds after a fatal failure, this task faults then, before the stop has ended. The exception says what is<br/>
   /// still running, and whether the endpoint still holds its process lock.</para>
   /// <para>An endpoint that hands itself over to another process<br/>
   /// (<see cref="ExactlyOnceEndpointBuilder.EnableProcessHandover"/>) completes this task once the other process<br/>
   /// can run the endpoint. The application can then end its process.</para>
   ///</remarks>
   Task Stopped { get; }

   ///<summary>Stops the endpoint. A stopped endpoint cannot be started again.</summary>
   ///<remarks>
   /// <para>Disposing the endpoint also stops it. Call this method first if the container's components must be<br/>
   /// disposed on a specific thread, such as a UI thread. Calling it again waits for the same stop.</para>
   /// <para>The endpoint finishes the calls and tessages that it has received, and the tevents queued for its<br/>
   /// observers. Calls that arrive later are rejected, and their callers wait for the endpoint's next process. If<br/>
   /// another process has requested the endpoint (<see cref="ExactlyOnceEndpointBuilder.EnableProcessHandover"/>),<br/>
   /// slow tueries are cancelled, as by <see cref="HandOverToSuccessorAsync"/>.</para>
   /// <para>Some tessages stay in the inbox until the endpoint's next start: those that wait to be retried and those<br/>
   /// ordered behind them, those in an offline partition (<see cref="TessageBus.IOrderingPartitions"/>), and the<br/>
   /// tommands of nontransactional handlers, whose running handling attempts are cancelled at once.</para>
   /// <para>Before you call this method, stop the application's own work that uses the endpoint. The stop waits<br/>
   /// for each unit of work that has published or sent through the endpoint, and rejects those that begin to do so<br/>
   /// later, with an <see cref="InvalidOperationException"/>.</para>
   /// <para>After 30 seconds, or if the endpoint has a fatal failure, the stop is forced: the tokens of running<br/>
   /// handlers are cancelled, and tessages that have not been handled are left for the endpoint's next start. If<br/>
   /// work is still running five seconds later, this method throws a <see cref="TimeoutException"/>, and the stop<br/>
   /// continues until that work has ended.</para>
   ///</remarks>
   ///<param name="cancellationToken">Forces the stop at once, instead of after 30 seconds. It does not cancel the<br/>
   /// stop.</param>
   ///<exception cref="InvalidOperationException">The method was called in a unit of work that has published or<br/>
   /// sent through the endpoint, which the stop would wait for. The endpoint is still running. Disposing the<br/>
   /// endpoint there throws it too.</exception>
   ///<exception cref="TimeoutException">Work was still running five seconds after the stop was forced.</exception>
   Task StopAsync(CancellationToken cancellationToken = default);

   ///<summary>Stops the endpoint as <see cref="StopAsync"/> does, when a new instance of it will soon start, such<br/>
   /// as when an application restarts to update itself. A program that looks the endpoint up with<br/>
   /// <c>InterprocessEndpointRegistry.GetAddressAsync</c> then waits for the new instance, instead of finding no<br/>
   /// endpoint.</summary>
   ///<remarks>
   /// <para>The program waits until the new instance announces the endpoint, or<br/>
   /// <paramref name="successorAnnouncementTimeout"/> has passed. Registries other than<br/>
   /// <c>InterprocessEndpointRegistry</c> do not support this: they get the address retracted, as by<br/>
   /// <see cref="StopAsync"/>. If the endpoint has already begun to stop and has retracted its address, this<br/>
   /// method only waits for that stop.</para>
   /// <para>Endpoints and <see cref="Typermedia.Client.TypermediaClient"/>s that call the endpoint wait for the<br/>
   /// new instance however this one was stopped.</para>
   /// <para>Unlike <see cref="StopAsync"/>, this method does not wait for slow tueries. It cancels those from other<br/>
   /// endpoints and <see cref="Typermedia.Client.TypermediaClient"/>s that are still running one second after the<br/>
   /// stop began. Their callers then wait for the new instance, and send the tueries to it. The result of a handler<br/>
   /// that finishes despite the cancellation is returned. So the handler of a slow tuery must observe its token:<br/>
   /// otherwise, the stop waits until the handler has ended, or until the stop is forced. Tommands, and tueries<br/>
   /// that the endpoint sent to itself, are finished as by <see cref="StopAsync"/>.</para>
   /// <para>A tuery that was cancelled throws a <see cref="Typermedia.TessageNotExecutedException"/> if its caller<br/>
   /// cannot reach the new instance before its handler-availability timeout or the call's deadline expires, or if<br/>
   /// the calling endpoint is stopping too.</para>
   /// <para>An endpoint that declares <see cref="ExactlyOnceEndpointBuilder.EnableProcessHandover"/> does all this<br/>
   /// by itself when it hands itself over.</para>
   ///</remarks>
   ///<param name="successorAnnouncementTimeout">How long after this instance has retracted its address the new one<br/>
   /// may take to announce the endpoint. Must be positive.</param>
   ///<param name="cancellationToken">Forces the stop at once, as for <see cref="StopAsync"/>.</param>
   ///<exception cref="InvalidOperationException">As for <see cref="StopAsync"/>.</exception>
   ///<exception cref="TimeoutException">As for <see cref="StopAsync"/>.</exception>
   Task HandOverToSuccessorAsync(TimeSpan successorAnnouncementTimeout, CancellationToken cancellationToken = default);

   ///<summary>Waits until the endpoint can reach a handler for each of <paramref name="readinessTypes"/>. Call it<br/>
   /// on a started endpoint, before the application accepts traffic, so that the first calls do not have to wait<br/>
   /// for other endpoints to be discovered.</summary>
   ///<remarks>
   /// <para>A handler can be reached when a send would not have to wait for it. That is when the endpoint handles<br/>
   /// the type itself, or else:</para>
   /// <list type="bullet">
   /// <item><description>For a tuery or typermedia tommand, when exactly one connected endpoint handles<br/>
   /// the type. For an <see cref="TessageTypes.IEndpointAddressedTypermediaTessage"/>, when at least one<br/>
   /// does.</description></item>
   /// <item><description>For an exactly-once or at-least-once tommand, when exactly one connected endpoint<br/>
   /// handles it, or none does and exactly one endpoint that handles it is known.</description></item>
   /// </list>
   ///</remarks>
   ///<param name="readinessTypes">The types whose handlers to wait for.</param>
   ///<param name="cancellationToken">Cancels the wait. The endpoint keeps running, and you can call this method<br/>
   /// again.</param>
   ///<param name="timeout">The longest time to wait. If null, the endpoint's handler-availability timeout<br/>
   /// (<see cref="EndpointBuilder.SetHandlerAvailabilityTimeout"/>).</param>
   ///<exception cref="EndpointNotReadyException">The timeout expired. The message names each type whose handler<br/>
   /// cannot be reached, and why.</exception>
   ///<exception cref="InvalidOperationException">The endpoint is not running, or began to stop during the wait.</exception>
   ///<exception cref="ObjectDisposedException">The endpoint has been disposed.</exception>
   ///<exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled during the<br/>
   /// wait.</exception>
#pragma warning disable CA1068 // Magnus, topic 70 (2026-12-02): callers pass the optional timeout more rarely than the cancellation token.
   Task AwaitReadinessAsync(ReadinessTypes readinessTypes, CancellationToken cancellationToken = default, TimeSpan? timeout = null);
#pragma warning restore CA1068
}
