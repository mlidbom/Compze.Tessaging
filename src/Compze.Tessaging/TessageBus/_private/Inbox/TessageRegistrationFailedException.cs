using Compze.Tessaging.Endpoints;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.TessageBus._private.Inbox;

class TessageRegistrationFailedException : Exception
{
   internal TessageId TessageId { get; }

   TessageRegistrationFailedException(TessageId tessageId, string message, Exception failure) : base(message, failure) => TessageId = tessageId;

   internal static TessageRegistrationFailedException CreateForStorageFailure(EndpointConfiguration endpoint, TransportTessage.Incoming tessage, Exception failure) =>
      new(tessage.TessageId,
          $"The endpoint {endpoint.Name} could not register the {Describe(tessage)} in its inbox, so it stops. "
        + "The sender retains the tessage, and those it sent after it, and delivers them once the endpoint runs again. "
        + "Remove the cause of the failure, the inner exception, and start the endpoint again.",
          failure);

   internal static TessageRegistrationFailedException CreateForPostStorageFailure(EndpointConfiguration endpoint, TransportTessage.Incoming tessage, Exception failure) =>
      new(tessage.TessageId,
          $"The endpoint {endpoint.Name} registered the {Describe(tessage)} in its inbox, and then failed before it could enqueue the tessage for handling, so it stops. "
        + "Its next start handles the tessage before those its sender sent after it. "
        + "Remove the cause of the failure, the inner exception, and start the endpoint again.",
          failure);

   static string Describe(TransportTessage.Incoming tessage) =>
      $"{(tessage.TessageTypeEnum == TransportTessageType.ExactlyOnceTevent ? "exactly-once tevent" : "exactly-once tommand")} {tessage.TessageId} "
    + $"of the type {tessage.TessageTypeId.Type.FullName}, at {tessage.DeliveryStreamPosition}";
}
