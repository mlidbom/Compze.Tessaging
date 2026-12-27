
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus;

///<summary>Sends exactly-once and at-least-once tommands from code that runs outside any unit of work. Each send<br/>
/// runs in a unit of work of its own. A singleton, so an application's classes can take it as a constructor<br/>
/// dependency. Only exactly-once endpoints have it.</summary>
///<remarks>Sending inside a transaction throws an <see cref="InvalidOperationException"/>. Use<br/>
/// <see cref="IUnitOfWorkTommandSender"/> there.</remarks>
public interface IIndependentTommandSender
{
   ///<summary>Sends <paramref name="tommand"/> in a unit of work of its own, on the calling thread. See<br/>
   /// <see cref="IUnitOfWorkTommandSender.Send"/>. When it returns, the unit of work has committed: the tommand<br/>
   /// has been handled, or is stored for delivery or later handling.</summary>
   ///<param name="tommand">The tommand to send.</param>
   ///<param name="cancellationToken">Cancels the send. The unit of work then rolls back.</param>
   void Send(IAtLeastOnceTommand tommand, CancellationToken cancellationToken = default);

   ///<summary>Sends <paramref name="tommand"/> in a unit of work of its own. See<br/>
   /// <see cref="IUnitOfWorkTommandSender.SendAsync"/>. When the task completes, the unit of work has committed:<br/>
   /// the tommand has been handled, or is stored for delivery or later handling.</summary>
   ///<param name="tommand">The tommand to send.</param>
   ///<param name="cancellationToken">Cancels the send. The unit of work then rolls back.</param>
   Task SendAsync(IAtLeastOnceTommand tommand, CancellationToken cancellationToken = default);
}
