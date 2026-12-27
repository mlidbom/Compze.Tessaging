using Compze.Internals.Contracts;

namespace Compze.Tessaging.TessageBus.AtLeastOnce;

///<summary>The decision of an <see cref="IRetryPolicy{TTommand}"/>: to attempt the tommand again after a delay,<br/>
/// counted from the failure, or to give up and mark it failed.</summary>
public interface ITommandRetryDecision
{
   internal TimeSpan? Delay { get; }
   ///<summary>Gives up on the tommand, which is then marked failed.</summary>
   public static ITommandRetryDecision GiveUp { get; } = new Decision(null);
   ///<summary>Attempts the tommand again when <paramref name="delay"/> has passed since the failure.<br/>
   /// <paramref name="delay"/> must not be negative.</summary>
   public static ITommandRetryDecision RetryAfter(TimeSpan delay)
   {
      Argument.Assert(delay >= TimeSpan.Zero);
      return new Decision(delay);
   }

   ///<summary>The implementation of <see cref="ITommandRetryDecision"/>. Use <see cref="GiveUp"/> or<br/>
   /// <see cref="RetryAfter"/> to get one.</summary>
   ///<param name="delay">The delay before the next attempt. Null to give up.</param>
   sealed class Decision(TimeSpan? delay) : ITommandRetryDecision
   {
      TimeSpan? ITommandRetryDecision.Delay => delay;
   }
}
