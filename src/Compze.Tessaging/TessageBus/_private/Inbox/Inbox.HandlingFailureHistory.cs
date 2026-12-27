using Compze.Tessaging._internal.SqlLayer;

namespace Compze.Tessaging.TessageBus._private.Inbox;

partial class Inbox
{
   internal sealed class HandlingFailureHistory
   {
      internal static HandlingFailureHistory None { get; } = new(failedHandlingAttempts: 0, failingDuration: TimeSpan.Zero);

      internal static HandlingFailureHistory FromStoredTessage(ITessagingSqlLayer.UnhandledTessage tessage) => new(tessage.FailedHandlingAttempts, tessage.FailingDuration);

      HandlingFailureHistory(int failedHandlingAttempts, TimeSpan failingDuration)
      {
         FailedHandlingAttempts = failedHandlingAttempts;
         FailingDuration = failingDuration;
      }

      internal int FailedHandlingAttempts { get; }
      internal TimeSpan FailingDuration { get; }

      internal HandlingFailureHistory WithFailedHandlingAttempt(TimeSpan failingDuration) => new(FailedHandlingAttempts + 1, failingDuration);
   }
}
