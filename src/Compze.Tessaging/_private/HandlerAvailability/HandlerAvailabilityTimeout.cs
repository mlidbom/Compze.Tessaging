using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging._private.HandlerAvailability;

partial class HandlerAvailabilityTimeout
{
   internal static readonly HandlerAvailabilityTimeout Default = new(TimeSpan.FromSeconds(30));

   internal TimeSpan Duration { get; }

   internal HandlerAvailabilityTimeout(TimeSpan duration) => Duration = duration;

   internal Countdown StartCountdown(TimeProvider clock) => new(Duration, clock);
}
