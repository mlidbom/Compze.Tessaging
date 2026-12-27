using Compze.Tessaging.Endpoints;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus._private.BestEffortDelivery;

sealed class SubscriberConfirmationRequest(EndpointId subscriber, Guid subscriberInstance, Guid publisherInstance) : ITuery<SubscriptionAcknowledgement>
{
   public EndpointId Subscriber { get; } = subscriber;
   public Guid SubscriberInstance { get; } = subscriberInstance;
   public Guid PublisherInstance { get; } = publisherInstance;
}
