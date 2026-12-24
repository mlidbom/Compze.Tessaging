using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Typermedia;

namespace Compze.Tessaging._private.Transport;

///<summary>A failed exchange with a peer. Delivery and discovery recognize this at the transport boundary so a new<br/>
/// caller-visible outcome cannot accidentally escape their retry policies and stop the endpoint.</summary>
sealed class PeerExchangeFailedException : Exception
{
   internal Exception CallerException { get; }

   ///<summary>What made the exchange fail, without what <see cref="CallerException"/> adds for the caller of a tuery or tommand: such as an<br/>
   /// <see cref="IOException"/>, a <see cref="TimeoutException"/> or a <see cref="ProtocolVersionMismatchException"/>.</summary>
   internal Exception Cause => CallerException.InnerException ?? CallerException;

   ///<summary>Whether the peer rejected the request because it is stopping: its handler never ran.</summary>
   internal bool IsPeerStopping => CallerException is EndpointStoppingBeforeExecutionException;

   ///<summary>Whether no process that serves the peer's address could be reached, so that the request was never sent. The peer's next process<br/>
   /// may be reachable a moment later, and so may this one. Not when a process there denied the connection, or speaks another<br/>
   /// protocol or another version of it.</summary>
   internal bool IsPeerUnreachable { get; private init; }

   ///<summary>Whether the connection to the peer was lost once the request was on its way and before its reply arrived. The peer may have executed<br/>
   /// the request, or may still be executing it. Not when this process itself closed the connection, or closed it because the peer broke<br/>
   /// the protocol.</summary>
   internal bool IsConnectionLost { get; private init; }

   internal PeerExchangeFailedException(Exception callerException) : base(callerException.Message, callerException) => CallerException = callerException;

   internal static PeerExchangeFailedException FromUnreachablePeer(string details, Exception cause) =>
      new(new TessageNotExecutedException(details, cause)) { IsPeerUnreachable = true };

   internal static PeerExchangeFailedException FromSendPreparationFailure(string details, Exception? cause = null) =>
      new(new TessageNotExecutedException(details, cause));

   internal static PeerExchangeFailedException FromLostConnection(EndpointAddress address, Exception cause) =>
      new(new TessageOutcomeUnknownException($"The connection to {address.Uri} was lost before a reply arrived, so the request may have been executed.", cause)) { IsConnectionLost = true };

   ///<summary>For a reply that says something that can't be: the failure of the process at <paramref name="address"/>, which says nothing of any other.</summary>
   internal static PeerExchangeFailedException FromInvalidReply(EndpointAddress address, Exception cause) =>
      FromMissingReply(address, new InvalidDataException($"The process at {address.Uri} gave an invalid answer: {cause.Message}", cause));

   internal static PeerExchangeFailedException FromMissingReply(EndpointAddress address, Exception cause) =>
      new(new TessageOutcomeUnknownException($"The exchange with {address.Uri} ended without a definitive reply.", cause));
}
