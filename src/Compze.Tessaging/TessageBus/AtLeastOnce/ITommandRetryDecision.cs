using Compze.Internals.Contracts;

namespace Compze.Tessaging.TessageBus.AtLeastOnce;

///<summary>The decision of an <see cref="IRetryPolicy{TTommand}"/>: to attempt the tommand again after a delay,<br/>
/// counted from the failure, or to give up and mark it failed.</summary>
public interface ITommandRetryDecision
{
   internal TimeSpan? Delay { get; }
   public static ITommandRetryDecision GiveUp { get; } = new Decision(null);
   public static ITommandRetryDecision RetryAfter(TimeSpan delay)
   {
      Argument.Assert(delay >= TimeSpan.Zero);
      return new Decision(delay);
   }

   sealed class Decision(TimeSpan? delay) : ITommandRetryDecision
   {
      TimeSpan? ITommandRetryDecision.Delay => delay;
   }
}
