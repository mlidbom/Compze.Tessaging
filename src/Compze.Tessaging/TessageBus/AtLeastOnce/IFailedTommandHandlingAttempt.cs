using Compze.Tessaging.Administration;

namespace Compze.Tessaging.TessageBus.AtLeastOnce;

///<summary>The failed handling attempt that an <see cref="IRetryPolicy{TTommand}"/> decides on. Its counts include<br/>
/// attempts from before a restart of the endpoint.</summary>
public interface IFailedTommandHandlingAttempt
{
   TommandHandlingAttemptId Id { get; }
   int FailedHandlingAttempts { get; }
   TimeSpan FailingDuration { get; }
   bool TimedOut { get; }
   HandlingFailure Failure { get; }
}
