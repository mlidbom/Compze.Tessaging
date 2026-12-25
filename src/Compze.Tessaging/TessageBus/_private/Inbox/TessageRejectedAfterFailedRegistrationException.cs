using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.TessageBus._private.Inbox;

class TessageRejectedAfterFailedRegistrationException : TessageRejectedByInboxException
{
   internal TessageRejectedAfterFailedRegistrationException(TransportTessage.Incoming tessage, TessageRegistrationFailedException failedRegistration)
      : base($"The inbox rejected tessage {tessage.TessageId}: it registers nothing more, since registering tessage {failedRegistration.TessageId} failed, and the endpoint is stopping. "
           + "The sender retains the tessage, and delivers it once the endpoint runs again.",
             failedRegistration) {}
}
