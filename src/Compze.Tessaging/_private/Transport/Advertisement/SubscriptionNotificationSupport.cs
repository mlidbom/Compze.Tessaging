using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging._private.Transport.Advertisement;

sealed class SubscriptionNotificationSupport
{
   public SubscriptionNotificationSupport(Guid instanceId, HashSet<EndpointId> publishersOfInterest)
   {
      Argument.Assert(instanceId != Guid.Empty);
      Argument.NotNull(publishersOfInterest);
      InstanceId = instanceId;
      PublishersOfInterest = publishersOfInterest;
   }

   public Guid InstanceId { get; }
   public HashSet<EndpointId> PublishersOfInterest { get; }
}
