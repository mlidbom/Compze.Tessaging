using System.Text.Json.Serialization;
using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints._private;

// ReSharper disable UnusedAutoPropertyAccessor.Global serilization requires it

namespace Compze.Tessaging._private.Transport.Advertisement;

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

   internal EndpointInstance Instance => new(Id, SubscriptionNotifications.InstanceId);
   public string Name { get; private set; }
   public EndpointId Id { get; private set;}
   public HashSet<string> HandledTessageTypes { get; private set;}
}
