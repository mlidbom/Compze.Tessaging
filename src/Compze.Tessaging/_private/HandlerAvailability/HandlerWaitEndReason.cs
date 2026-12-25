using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging._private.HandlerAvailability;

sealed class HandlerWaitEndReason
{
   internal static readonly HandlerWaitEndReason EndpointStop = new(
      "The send did not wait any longer for that to change, since the endpoint was stopping. "
      + $"Let an endpoint discover the endpoints it sends to before stopping it: {nameof(IEndpoint)}.{nameof(IEndpoint.AwaitReadinessAsync)} waits for that.");

   internal static readonly HandlerWaitEndReason ClientDisposal = new("The call did not wait any longer for that to change, since the client was being disposed.");

   internal static HandlerWaitEndReason FromTimeout(TimeSpan timeout) => new($"That did not change within the handler-availability timeout (waited {timeout.TotalSeconds:0.###}s).");

   internal string Description { get; }

   HandlerWaitEndReason(string description) => Description = description;
}
