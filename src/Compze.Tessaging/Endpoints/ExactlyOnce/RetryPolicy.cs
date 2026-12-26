using Compze.Internals.Contracts;
using Compze.Tessaging.TessageBus.AtLeastOnce;
using Compze.Tessaging.TessageBus._private.TessageHandling;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Endpoints.ExactlyOnce;

///<summary>How long an exactly-once endpoint retries a tessage whose handling fails, before it gives up and marks<br/>
/// the tessage failed. The default is 5 minutes. Set it with<br/>
/// <see cref="ExactlyOnceEndpointBuilder.UseRetryPolicy"/> or<br/>
/// <see cref="ExactlyOnceEndpointDeclaration{TIdentity}.RetryPolicy"/>.</summary>
///<remarks>
/// <para>The delay between the attempts begins short and grows. Until the tessage is handled or marked failed, the<br/>
/// tessages ordered behind it wait. A tessage that is marked failed is not handled again, not after a restart<br/>
/// either, until it is retried through <see cref="Administration.ITessagingAdministration"/>.</para>
/// <para>Only time during which the endpoint runs and can reach its database counts. It adds up across restarts.</para>
/// <para>A tessage that the endpoint cannot deserialize is marked failed at its first handling attempt, unless the<br/>
/// policy is <see cref="RetryForever"/>.</para>
///</remarks>
public sealed class RetryPolicy : IRetryPolicy<IAtLeastOnceTommand>
{
   readonly TimeSpan? _maxRetryDuration;

   RetryPolicy(TimeSpan? maxRetryDuration) => _maxRetryDuration = maxRetryDuration;

   ///<summary>Retries a tessage for <paramref name="maxRetryDuration"/>, and then marks it failed.<br/>
   /// <see cref="TimeSpan.Zero"/> marks it failed at its first failure.</summary>
   public static RetryPolicy GiveUpAfter(TimeSpan maxRetryDuration)
   {
      Argument.Assert(maxRetryDuration >= TimeSpan.Zero);
      return new RetryPolicy(maxRetryDuration);
   }

   ///<summary>Retries a tessage until it is handled, however long that takes. The tessages ordered behind it wait.</summary>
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
