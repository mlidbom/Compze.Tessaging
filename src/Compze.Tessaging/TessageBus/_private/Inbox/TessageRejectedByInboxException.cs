namespace Compze.Tessaging.TessageBus._private.Inbox;

abstract class TessageRejectedByInboxException : Exception
{
   private protected TessageRejectedByInboxException(string message) : base(message) {}

   private protected TessageRejectedByInboxException(string message, Exception innerException) : base(message, innerException) {}
}
