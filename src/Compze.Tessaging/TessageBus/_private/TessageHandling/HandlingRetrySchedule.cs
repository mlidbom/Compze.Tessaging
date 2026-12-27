namespace Compze.Tessaging.TessageBus._private.TessageHandling;

class HandlingRetrySchedule
{
   const int ImmediateHandlingAttempts = 3;
   static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(1);
   static readonly TimeSpan LongestDelay = TimeSpan.FromMinutes(1);

   int _consecutiveFailures;

   internal TimeSpan RecordFailureAndGetRetryDelay() => GetRetryDelay(++_consecutiveFailures);

   internal static TimeSpan GetRetryDelay(int failedHandlingAttempts)
   {
      if(failedHandlingAttempts < ImmediateHandlingAttempts) return TimeSpan.Zero;

      var doublingCount = Math.Min(failedHandlingAttempts - ImmediateHandlingAttempts, 10);
      var delay = FirstDelay * (1 << doublingCount);
      return delay < LongestDelay ? delay : LongestDelay;
   }
}
