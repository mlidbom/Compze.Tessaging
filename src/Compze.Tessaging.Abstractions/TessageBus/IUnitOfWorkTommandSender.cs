
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus;

///<summary>Sends exactly-once and at-least-once tommands in the caller's unit of work. Use<br/>
/// <see cref="IIndependentTommandSender"/> in code that runs outside any unit of work. Only exactly-once endpoints<br/>
/// have it.</summary>
///<remarks>
/// <para>Where the tommand's handler is determines when it runs:</para>
/// <list type="bullet">
/// <item><description>A handler in this endpoint runs in the caller's transaction, before the send<br/>
/// returns. If it throws, the send throws.</description></item>
/// <item><description>A deferred or nontransactional handler in this endpoint runs after the caller's<br/>
/// unit of work has committed.</description></item>
/// <item><description>A handler in another endpoint runs after the caller's unit of work has committed.<br/>
/// The tommand is stored until that endpoint has received it, and reaches it in the order in which the<br/>
/// senders' units of work committed.</description></item>
/// </list>
/// <para>If the unit of work rolls back, the tommand is not sent.</para>
/// <para>If no endpoint that handles the tommand is known, or several are known and none is connected, the send<br/>
/// waits for up to the endpoint's handler-availability timeout, and then throws. It throws a<br/>
/// <c>NoHandlerForTessageTypeException</c> if none is known. A known endpoint does not have to be running.</para>
///</remarks>
public interface IUnitOfWorkTommandSender
{
   ///<summary>Sends <paramref name="tommand"/> on the calling thread. If its handler runs in the caller's unit of<br/>
   /// work, the handler must be synchronous.</summary>
   ///<param name="tommand">The tommand to send.</param>
   ///<param name="cancellationToken">Cancels the wait for an endpoint that handles the tommand.</param>
   ///<exception cref="InvalidOperationException">The handler would run in the caller's unit of work, and is<br/>
   /// asynchronous. It has not run.</exception>
   ///<exception cref="Validation.Exceptions.TransactionPolicyViolationException">There is no ambient transaction.</exception>
   ///<exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled before the<br/>
   /// tommand was sent.</exception>
   void Send(IAtLeastOnceTommand tommand, CancellationToken cancellationToken = default);

   ///<summary>Sends <paramref name="tommand"/>.</summary>
   ///<param name="tommand">The tommand to send.</param>
   ///<param name="cancellationToken">Passed to a handler that runs in the caller's unit of work. Also cancels the<br/>
   /// wait for an endpoint that handles the tommand. Cancelling it after the send has completed has no effect: the<br/>
   /// tommand is delivered if the unit of work commits.</param>
   ///<exception cref="Validation.Exceptions.TransactionPolicyViolationException">There is no ambient transaction.</exception>
   ///<exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled before the<br/>
   /// send had completed.</exception>
   Task SendAsync(IAtLeastOnceTommand tommand, CancellationToken cancellationToken = default);
}
