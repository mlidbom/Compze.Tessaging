using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging._private.Transport.Advertisement;

///<summary>The part of <see cref="EndpointInformation"/> that says which instance of the endpoint this is, and from which publishers it wants subscription<br/>
/// notifications: none when it has no handlers for them.</summary>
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
