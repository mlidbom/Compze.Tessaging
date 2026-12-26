using Compze.Tessaging.Administration;

namespace Compze.Tessaging.TessageBus.AtLeastOnce;

///<summary>The failed handling attempt that an <see cref="IRetryPolicy{TTommand}"/> decides on. Its counts include<br/>
/// attempts from before a restart of the endpoint.</summary>
public interface IFailedTommandHandlingAttempt
{
   ///<summary>The id of the failed attempt.</summary>
   TommandHandlingAttemptId Id { get; }
   ///<summary>How many attempts to handle the tommand have failed, including this one.</summary>
   int FailedHandlingAttempts { get; }
   ///<summary>How long the handling has been failing: the duration of the failed attempts and the delays between<br/>
   /// them. Time during which the endpoint did not run counts only as part of a delay.</summary>
   TimeSpan FailingDuration { get; }
   ///<summary>Whether the attempt failed because it exceeded<br/>
   /// <see cref="TommandExecutionPolicy{TTommand}.HandlingAttemptTimeout"/>.</summary>
   bool TimedOut { get; }
   ///<summary>What the attempt failed with.</summary>
   HandlingFailure Failure { get; }
}
