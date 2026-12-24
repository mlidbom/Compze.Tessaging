using System.Text.Json.Serialization;
using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints._private;

// ReSharper disable UnusedAutoPropertyAccessor.Global serilization requires it

namespace Compze.Tessaging._private.Transport.Advertisement;

///<summary>The endpoint discovery response: who the endpoint is and its one advertisement — every remotable tessage type it<br/>
/// serves, of every kind (tevent subscriptions, tommands, tueries, typermedia tommands), as canonical type-id strings.<br/>
/// A plain wire shape serialized by the fixed <see cref="EndpointInformationQuerySerializer"/> format.</summary>
///<remarks>It can't be constructed without a required part. An answer that lacks one must never be taken for one that says so: were missing <see cref="HandledTessageTypes"/><br/>
/// taken for none, every tessage that is still to be delivered to the endpoint would be stranded for good. Only <see cref="SubscriptionNotifications"/> is optional.</remarks>
class EndpointInformation
{
   [JsonConstructor]
   public EndpointInformation(string name, EndpointId id, HashSet<string> handledTessageTypes, SubscriptionNotificationSupport? subscriptionNotifications = null)
   {
      Argument.NotNull(name);
      Argument.NotNull(id);
      Argument.NotNull(handledTessageTypes);
      SubscriptionNotifications = subscriptionNotifications;
      Name = name;
      Id = id;
      HandledTessageTypes = handledTessageTypes;
   }

   ///<summary>Every Compze endpoint of this process's transport protocol version advertises it. An answer without it is accepted: the endpoint's ordinary subscriptions<br/>
   /// still apply, and it neither gets nor sends subscription notifications.</summary>
   public SubscriptionNotificationSupport? SubscriptionNotifications { get; }

   internal bool HasSameAdvertisedIdentityAs(EndpointInformation serving) =>
      Id == serving.Id && SubscriptionNotifications?.InstanceId == serving.SubscriptionNotifications?.InstanceId;

   ///<summary>The instance of the endpoint that responded to discovery with this advertisement. Every endpoint that speaks this<br/>
   /// process's transport protocol version advertises it.</summary>
   internal EndpointInstance Instance => new(Id, SubscriptionNotifications._assert().NotNull().InstanceId);
   public string Name { get; private set; }
   public EndpointId Id { get; private set;}
   public HashSet<string> HandledTessageTypes { get; private set;}
}
