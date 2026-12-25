using Compze.Internals.Contracts;
using Compze.Tessaging.TessageBus.AtLeastOnce;
using Compze.Tessaging.TessageBus._private.TessageHandling;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Endpoints.ExactlyOnce;

///<summary>How an exactly-once endpoint retries a tessage whose handling fails: with a delay that grows, until it gives up and<br/>
/// marks the tessage failed, <see cref="GiveUpAfter"/> a time, 5 minutes unless the endpoint declares otherwise, or never, with<br/>
/// <see cref="RetryForever"/>. Declared on the endpoint, through <see cref="ExactlyOnceEndpointBuilder.UseRetryPolicy"/> or<br/>
/// <see cref="ExactlyOnceEndpointDeclaration{TIdentity}.RetryPolicy"/>.</summary>
///<remarks>An exactly-once endpoint handles its exactly-once tessages one at a time, in the order they arrived, so every<br/>
/// tessage behind one that is being retried waits for it. Marking a tessage failed lets the endpoint go on with them, and<br/>
/// takes the failed tessage out of the order: it isn't handled again, not after a restart either, until an<br/>
/// administrator retries it, once the cause of its failure is fixed. <see cref="RetryForever"/> preserves the order whatever it<br/>
/// costs the tessages behind it.<br/>
/// A tessage whose body the endpoint can't deserialize is marked failed at its first handling attempt, whatever time the policy allows: no<br/>
/// attempt can fix that. <see cref="RetryForever"/> retries it all the same, for a deployment that can read it to handle it.</remarks>
///<remarks>The time that counts is the time spent retrying: how long the tessage's handling has been failing while the endpoint<br/>
/// runs and can reach its database. It carries across restarts. Neither the time the endpoint is down counts, nor the time its<br/>
/// own database is unreachable: then it is the endpoint that is failing, not the tessage. As the policy gives up, the last attempt<br/>
/// is made. The delays between the attempts are the endpoint's to choose: they begin short and grow.</remarks>
public sealed class RetryPolicy : IRetryPolicy<IAtLeastOnceTommand>
{
   readonly TimeSpan? _maxRetryDuration;

   RetryPolicy(TimeSpan? maxRetryDuration) => _maxRetryDuration = maxRetryDuration;

   ///<summary>Retries a tessage whose handling fails until it has been retried for <paramref name="maxRetryDuration"/>, then gives<br/>
   /// up and marks it failed. <see cref="TimeSpan.Zero"/> gives up at its first failure.</summary>
   public static RetryPolicy GiveUpAfter(TimeSpan maxRetryDuration)
   {
      Argument.Assert(maxRetryDuration >= TimeSpan.Zero);
      return new RetryPolicy(maxRetryDuration);
   }

   ///<summary>Retries a tessage whose handling fails until it is handled, however long that takes: the endpoint never gives up<br/>
   /// on a tessage, and nothing behind it is handled until it is.</summary>
   public static RetryPolicy RetryForever { get; } = new(maxRetryDuration: null);

   internal static RetryPolicy Default { get; } = GiveUpAfter(TimeSpan.FromMinutes(5));

   internal bool HasReachedRetryLimit(TimeSpan failingDuration) => _maxRetryDuration is {} maxRetryDuration && failingDuration >= maxRetryDuration;

   internal bool GivesUpOnPermanentFailure => _maxRetryDuration != null;

   internal TimeSpan? GetRemainingRetryDuration(TimeSpan failingDuration) => _maxRetryDuration - failingDuration;

   ITommandRetryDecision IRetryPolicy<IAtLeastOnceTommand>.Decide(IAtLeastOnceTommand tommand, IFailedTommandHandlingAttempt failedAttempt)
   {
      if(HasReachedRetryLimit(failedAttempt.FailingDuration)) return ITommandRetryDecision.GiveUp;
      var delay = HandlingRetrySchedule.GetRetryDelay(failedAttempt.FailedHandlingAttempts);
      return ITommandRetryDecision.RetryAfter(GetRemainingRetryDuration(failedAttempt.FailingDuration) is {} remainingDuration && remainingDuration < delay ? remainingDuration : delay);
   }

   public override string ToString() => _maxRetryDuration is {} maxRetryDuration ? $"giving up after {maxRetryDuration} of retrying" : "retrying forever";
}
