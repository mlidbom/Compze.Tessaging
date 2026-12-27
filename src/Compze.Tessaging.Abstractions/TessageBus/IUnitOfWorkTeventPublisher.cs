
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus;

///<summary>Publishes tevents in the caller's unit of work. Use <see cref="IIndependentTeventPublisher"/> in code<br/>
/// that runs outside any unit of work.</summary>
///<remarks>
/// <para>The tevent's handlers in this endpoint run in the caller's transaction, before the publish returns. If<br/>
/// one throws, the publish throws.</para>
/// <para>The tevent is passed to this endpoint's observers, and delivered to other endpoints that subscribe to it,<br/>
/// only if the unit of work commits. Its type determines how it is delivered to them:</para>
/// <list type="bullet">
/// <item><description>An <see cref="IExactlyOnceTevent"/> is delivered exactly once.</description></item>
/// <item><description>Any other <see cref="IRemotableTevent"/> is delivered best-effort: it can be lost.<br/>
/// Publishing it throws a <c>BestEffortTeventQueueOverflowException</c> if 10,000 tevents are already<br/>
/// queued for a subscriber.</description></item>
/// <item><description>Any other tevent is not delivered to other endpoints.</description></item>
/// </list>
/// <para>Tevents reach each subscriber in the order in which the units of work that published them committed. In a<br/>
/// container without endpoints, a tevent of any type reaches only the handlers and observers in the container.</para>
///</remarks>
public interface IUnitOfWorkTeventPublisher
{
   ///<summary>Publishes <paramref name="tevent"/> on the calling thread. It can run only synchronous handlers.</summary>
   ///<remarks>Use <see cref="PublishAsync"/> if a handler of the tevent in this endpoint is asynchronous. A<br/>
   /// taggregate publishes its tevents synchronously, so their handlers in the taggregate's own endpoint must be<br/>
   /// synchronous.</remarks>
   ///<exception cref="InvalidOperationException">A handler of the tevent in this endpoint is asynchronous, there<br/>
   /// is no ambient transaction, or the endpoint cannot deliver a tevent of this type. No handler has run.</exception>
   void Publish(ITevent tevent);

   ///<summary>Schedules <paramref name="tevent"/> to be published at <paramref name="earliestHandlingTime"/> or<br/>
   /// later, if the caller's unit of work commits. Only exactly-once endpoints can do this.</summary>
   ///<remarks>The tevent is published in a new unit of work, to the endpoints that subscribe to it then. If this<br/>
   /// endpoint is not running at that time, the tevent is published after its next start.</remarks>
   ///<param name="tevent">The tevent, without an <see cref="IPublisherTevent{TTevent}"/> wrapper.</param>
   ///<param name="earliestHandlingTime">Compared with the endpoint's clock: the <see cref="TimeProvider"/> in its<br/>
   /// container.</param>
   void PublishAt(IExactlyOnceTevent tevent, DateTimeOffset earliestHandlingTime);

   ///<summary>Schedules <paramref name="tevent"/> as <see cref="PublishAt"/> does.</summary>
   ///<param name="tevent">The tevent, without an <see cref="IPublisherTevent{TTevent}"/> wrapper.</param>
   ///<param name="earliestHandlingTime">Compared with the endpoint's clock: the <see cref="TimeProvider"/> in its<br/>
   /// container.</param>
   ///<param name="cancellationToken">If it is cancelled before the method returns, the method throws an<br/>
   /// <see cref="OperationCanceledException"/>.</param>
   Task PublishAtAsync(IExactlyOnceTevent tevent, DateTimeOffset earliestHandlingTime, CancellationToken cancellationToken = default);

   ///<summary>Publishes <paramref name="tevent"/>. It can run both synchronous and asynchronous handlers.</summary>
   ///<param name="tevent">The tevent to publish.</param>
   ///<param name="cancellationToken">Passed to the handlers that run in this endpoint. Cancelling it after the<br/>
   /// publish has completed has no effect: the tevent is delivered if the unit of work commits.</param>
   ///<exception cref="InvalidOperationException">There is no ambient transaction, or the endpoint cannot deliver a<br/>
   /// tevent of this type. No handler has run.</exception>
   ///<exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled before the<br/>
   /// publish had completed.</exception>
   Task PublishAsync(ITevent tevent, CancellationToken cancellationToken = default);
}
