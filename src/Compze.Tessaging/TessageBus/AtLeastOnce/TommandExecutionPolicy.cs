using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus.AtLeastOnce;

///<summary>How an endpoint runs the handling attempts of a nontransactional tommand handler, and what it does when<br/>
/// it gives up on a tommand.</summary>
public sealed class TommandExecutionPolicy<TTommand> where TTommand : IAtLeastOnceTommand
{
   ///<summary>How long a handling attempt may run before its token<br/>
   /// (<see cref="ITommandHandlingAttempt.CancellationToken"/>) is cancelled and the attempt counts as failed. A<br/>
   /// handler that ignores the token still counts toward <see cref="MaximumConcurrentHandlingAttempts"/> until it<br/>
   /// returns, and its result is discarded.</summary>
   public required TimeSpan HandlingAttemptTimeout { get; init; }
   ///<summary>How many handling attempts of this handler can run at the same time in the endpoint. Must be at<br/>
   /// least 1.</summary>
   public required int MaximumConcurrentHandlingAttempts { get; init; }
   ///<summary>Decides whether and when a tommand is attempted again after a failed attempt.</summary>
   public required IRetryPolicy<TTommand> RetryPolicy { get; init; }

   ///<summary>Creates the result of a tommand that <see cref="RetryPolicy"/> has given up on. Its tessages are<br/>
   /// published and sent in the same transaction that marks the tommand failed. If null, nothing is published or<br/>
   /// sent.</summary>
   ///<remarks>It is called outside any transaction, and can be called again for the same tommand after a crash, so<br/>
   /// it must have no side effects.</remarks>
   public Func<TTommand, IGivingUpContext, TommandHandlerResult>? OnGivingUp { get; init; }
}
