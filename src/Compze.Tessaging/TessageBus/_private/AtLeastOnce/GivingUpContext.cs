using Compze.Tessaging.Administration;
using Compze.Tessaging.TessageBus.AtLeastOnce;

namespace Compze.Tessaging.TessageBus._private.AtLeastOnce;

sealed class GivingUpContext(HandlingFailure failure, TimeProvider timeProvider) : IGivingUpContext
{
   public HandlingFailure Failure { get; } = failure;
   public TimeProvider TimeProvider { get; } = timeProvider;
}
