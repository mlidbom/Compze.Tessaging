using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Typermedia;

namespace Compze.Tessaging._private.Transport;

sealed class PeerExchangeFailedException : Exception
{
   internal Exception CallerException { get; }

   internal Exception Cause => CallerException.InnerException ?? CallerException;

   internal bool IsPeerStopping => CallerException is EndpointStoppingBeforeExecutionException;

   internal bool IsPeerUnreachable { get; private init; }

   ///<summary>Whether nothing was sent because another instance than the one that the request is meant for listens at<br/>
   /// the address. <see cref="IsPeerUnreachable"/> is then true too.</summary>
   internal bool IsInstanceMismatch => Cause is EndpointInstanceMismatchException;

   internal bool IsConnectionLost { get; private init; }

   internal PeerExchangeFailedException(Exception callerException) : base(callerException.Message, callerException) => CallerException = callerException;

   internal static PeerExchangeFailedException FromUnreachablePeer(string details, Exception cause) =>
      new(new TessageNotExecutedException(details, cause)) { IsPeerUnreachable = true };

   internal static PeerExchangeFailedException FromInstanceMismatch(EndpointAddress address, EndpointInstance expected, EndpointInstance reached)
   {
      var mismatch = new EndpointInstanceMismatchException(expected, reached);
      return FromUnreachablePeer($"Could not send to {address}: {mismatch.Message}", mismatch);
   }

   internal static PeerExchangeFailedException FromSendPreparationFailure(string details, Exception? cause = null) =>
      new(new TessageNotExecutedException(details, cause));

   internal static PeerExchangeFailedException FromLostConnection(EndpointAddress address, Exception cause) =>
      new(new TessageOutcomeUnknownException($"The connection to {address.Uri} was lost before a reply arrived, so the request may have been executed.", cause)) { IsConnectionLost = true };

   internal static PeerExchangeFailedException FromInvalidReply(EndpointAddress address, Exception cause) =>
      FromMissingReply(address, new InvalidDataException($"The process at {address.Uri} sent an invalid response: {cause.Message}", cause));

   internal static PeerExchangeFailedException FromMissingReply(EndpointAddress address, Exception cause) =>
      new(new TessageOutcomeUnknownException($"The request to {address.Uri} ended without a response that shows whether it was executed.", cause));
}
