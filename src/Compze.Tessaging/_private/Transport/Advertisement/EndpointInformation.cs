using System.Text.Json.Serialization;
using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints._private;

// ReSharper disable UnusedAutoPropertyAccessor.Global serilization requires it

namespace Compze.Tessaging._private.Transport.Advertisement;

///<summary>The endpoint discovery response: who the endpoint is and its one advertisement — every remotable tessage type it<br/>
/// serves, of every kind (tevent subscriptions, tommands, tueries, typermedia tommands), as canonical type-id strings.<br/>
/// A plain wire shape serialized by the fixed <see cref="EndpointInformationQuerySerializer"/> format.</summary>
///<remarks>It's complete, or can't be constructed. An answer from which a part is missing must never be taken for one that says so: were missing <see cref="HandledTessageTypes"/><br/>
/// taken for none, every tessage that is still to be delivered to the endpoint would be stranded for good.</remarks>
class EndpointInformation
{
   [JsonConstructor]
   public EndpointInformation(string name, EndpointId id, HashSet<string> handledTessageTypes, SubscriptionNotificationSupport subscriptionNotifications)
   {
      Argument.NotNull(name);
      Argument.NotNull(id);
      Argument.NotNull(handledTessageTypes);
      Argument.NotNull(subscriptionNotifications);
      SubscriptionNotifications = subscriptionNotifications;
      Name = name;
      Id = id;
      HandledTessageTypes = handledTessageTypes;
   }

   public SubscriptionNotificationSupport SubscriptionNotifications { get; }

   internal bool HasSameAdvertisedIdentityAs(EndpointInformation serving) =>
      Id == serving.Id && SubscriptionNotifications.InstanceId == serving.SubscriptionNotifications.InstanceId;

   ///<summary>The instance of the endpoint that responded to discovery with this advertisement.</summary>
   internal EndpointInstance Instance => new(Id, SubscriptionNotifications.InstanceId);
   public string Name { get; private set; }
   public EndpointId Id { get; private set;}
   public HashSet<string> HandledTessageTypes { get; private set;}
}
