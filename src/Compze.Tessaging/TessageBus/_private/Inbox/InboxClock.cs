using Compze.Tessaging._private.Clocks;

namespace Compze.Tessaging.TessageBus._private.Inbox;

sealed class InboxClock(TimeProvider timeProvider) : AlarmClock(timeProvider)
{
   internal DateTime UtcNowWithStoragePrecision => UtcNow.TruncateToMicroseconds();

   internal bool HasReached(DateTime? time) => time is {} instant && instant <= UtcNow;
}
