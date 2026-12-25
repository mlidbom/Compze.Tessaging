using Compze.Tessaging.Endpoints;
using Compze.Internals.Contracts;

namespace Compze.Tessaging._internal.SqlLayer;

class EndpointTableSet
{
   const int MaximumEndpointNameLength = 28;

   public string Prefix { get; }

   public string InboxTessages { get; }
   public string TommandRunnerOwnership { get; }
   public string InboxDeliveryStreamAdmissions { get; }
   public string OutboxTessages { get; }
   public string OutboxTessageDispatching { get; }
   public string OutboxDeliveryStreamCounters { get; }
   public string OutboxHeldTevents { get; }
   public string OutboxHeldTeventTypeClosures { get; }
   public string Peers { get; }
   public string PeerHandledTessageTypes { get; }

   EndpointTableSet(string prefix)
   {
      Prefix = prefix;
      TommandRunnerOwnership = $"{prefix}_TommandRunnerOwnership";
      InboxTessages = $"{prefix}_InboxTessages";
      InboxDeliveryStreamAdmissions = $"{prefix}_InboxDeliveryStreamAdmissions";
      OutboxTessages = $"{prefix}_OutboxTessages";
      OutboxTessageDispatching = $"{prefix}_OutboxTessageDispatching";
      OutboxDeliveryStreamCounters = $"{prefix}_OutboxDeliveryStreamCounters";
      OutboxHeldTevents = $"{prefix}_OutboxHeldTevents";
      OutboxHeldTeventTypeClosures = $"{prefix}_OutboxHeldTeventTypeClosures";
      Peers = $"{prefix}_Peers";
      PeerHandledTessageTypes = $"{prefix}_PeerHandledTessageTypes";
   }

   public static EndpointTableSet FromEndpoint(EndpointConfiguration endpoint) => FromName(endpoint.Name);

   internal static EndpointTableSet FromName(string endpointName)
   {
      AssertValidTablePrefix(endpointName);
      return new EndpointTableSet(endpointName);
   }

   internal static EndpointTableSet FromNumber(string endpointName, int number)
   {
      AssertValidTablePrefix(endpointName);
      return new EndpointTableSet($"E{number}");
   }

   static void AssertValidTablePrefix(string name)
   {
      State.Assert(IsValidTablePrefixSyntax(name),
                   $"Endpoint name '{name}' cannot prefix the endpoint's table-set in the domain database it joins: an exactly-once endpoint's name is identifier material — a letter followed by letters, digits, or underscores.");
      State.Assert(name.Length <= MaximumEndpointNameLength,
                   $"Endpoint name '{name}' is {name.Length} characters; the cap is {MaximumEndpointNameLength}, so that every identifier the endpoint's table-set generates fits PostgreSQL's 63-byte identifier limit.");
   }

   static bool IsValidTablePrefixSyntax(string name) =>
      name.Length > 0 && char.IsAsciiLetter(name[0]) && name.All(character => char.IsAsciiLetterOrDigit(character) || character == '_');
}
