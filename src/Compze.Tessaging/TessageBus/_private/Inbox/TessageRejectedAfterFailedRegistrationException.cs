using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.TessageBus._private.Inbox;

class TessageRejectedAfterFailedRegistrationException : TessageRejectedByInboxException
{
   internal TessageRejectedAfterFailedRegistrationException(TransportTessage.Incoming tessage, TessageRegistrationFailedException failedRegistration)
      : base($"The inbox rejected tessage {tessage.TessageId}, because the registration of tessage {failedRegistration.TessageId} has failed and the endpoint is stopping. "
           + "The sender retains the rejected tessage, and delivers it when the endpoint runs again.",
             failedRegistration) {}
}
