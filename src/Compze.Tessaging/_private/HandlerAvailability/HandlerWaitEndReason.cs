using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging._private.HandlerAvailability;

sealed class HandlerWaitEndReason
{
   internal static readonly HandlerWaitEndReason EndpointStop = new(
      "The send did not wait any longer for this to change, because the endpoint was stopping. "
      + $"Before you stop an endpoint, wait until it has discovered the endpoints that it sends to, by awaiting {nameof(IEndpoint)}.{nameof(IEndpoint.AwaitReadinessAsync)}.");

   internal static readonly HandlerWaitEndReason ClientDisposal = new("The call did not wait any longer for this to change, because the client was being disposed.");

   internal static HandlerWaitEndReason FromTimeout(TimeSpan timeout) => new($"This did not change before the handler-availability timeout expired (waited {timeout.TotalSeconds:0.###}s).");

   internal string Description { get; }

   HandlerWaitEndReason(string description) => Description = description;
}
