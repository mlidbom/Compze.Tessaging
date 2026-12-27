using Compze.Tessaging.Endpoints;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.TessageBus._private.Inbox;

class TessageRegistrationFailedException : Exception
{
   internal TessageId TessageId { get; }

   TessageRegistrationFailedException(TessageId tessageId, string message, Exception failure) : base(message, failure) => TessageId = tessageId;

   internal static TessageRegistrationFailedException CreateForStorageFailure(EndpointConfiguration endpoint, TransportTessage.Incoming tessage, Exception failure) =>
      new(tessage.TessageId,
          $"The endpoint {endpoint.Name} could not register the {Describe(tessage)} in its inbox, so it stops. "
        + "The sender retains this tessage and those that it sent after it, and delivers them when the endpoint runs again. "
        + "The inner exception contains the cause of the failure. Fix it, and start the endpoint again.",
          failure);

   internal static TessageRegistrationFailedException CreateForPostStorageFailure(EndpointConfiguration endpoint, TransportTessage.Incoming tessage, Exception failure) =>
      new(tessage.TessageId,
          $"The endpoint {endpoint.Name} registered the {Describe(tessage)} in its inbox, but then failed before it could enqueue the tessage for handling, so it stops. "
        + "When it starts again, it handles this tessage before those that the sender sent after it. "
        + "The inner exception contains the cause of the failure. Fix it, and start the endpoint again.",
          failure);

   static string Describe(TransportTessage.Incoming tessage) =>
      $"{(tessage.TessageTypeEnum == TransportTessageType.ExactlyOnceTevent ? "exactly-once tevent" : "exactly-once tommand")} {tessage.TessageId} "
    + $"of the type {tessage.TessageTypeId.Type.FullName}, at {tessage.DeliveryStreamPosition}";
}
