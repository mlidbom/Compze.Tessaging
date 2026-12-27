using Compze.Internals.Contracts;
using Compze.Tessaging.Typermedia;
using System.Text;

namespace Compze.Tessaging._private.Transport;

enum TransportOutcome : byte
{
   Success = 1,
   HandlerFailed = 2,
   StoppingBeforeExecution = 3,
   ExpiredBeforeExecution = 4,
   RejectedBeforeExecution = 5,
   OutcomeUnknown = 6,
   RejectedAwaitingPredecessor = 7
}

sealed class TransportResponse
{
   internal TransportOutcome Outcome { get; }
   internal string Payload { get; }
   internal string FailureType { get; }
   internal string Detail { get; }

   internal string? FailureMessage { get; }

   internal long? LastAdmittedSequenceNumber { get; }

   TransportResponse(TransportOutcome outcome, string payload = "", string failureType = "", string detail = "", string? failureMessage = null, long? lastAdmittedSequenceNumber = null)
   {
      if((outcome == TransportOutcome.HandlerFailed) != (failureMessage != null)) throw new InvalidDataException($"Invalid failure message for {outcome}.");
      if((outcome == TransportOutcome.RejectedAwaitingPredecessor) != lastAdmittedSequenceNumber.HasValue) throw new InvalidDataException($"Invalid last admitted sequence number for {outcome}.");
      Outcome = outcome;
      Payload = payload;
      FailureType = failureType;
      Detail = detail;
      FailureMessage = failureMessage;
      LastAdmittedSequenceNumber = lastAdmittedSequenceNumber;
   }

   internal static TransportResponse Success(string payload) => new(TransportOutcome.Success, payload);
   internal static TransportResponse Stopping { get; } = new(TransportOutcome.StoppingBeforeExecution);
   internal static TransportResponse Expired { get; } = new(TransportOutcome.ExpiredBeforeExecution);

   const string DeadlineExpired = "Compze.DeadlineExpiredDuringExecution";
   internal static TransportResponse DeadlineExpiredDuringExecution() =>
      Failure(TransportOutcome.OutcomeUnknown, DeadlineExpired, "The deadline expired while the request was being executed.");

   internal static TransportResponse Failure(TransportOutcome outcome, Exception exception) =>
      Failure(outcome, exception.GetType().FullName!, exception.ToString());

   internal static TransportResponse Failure(TransportOutcome outcome, string failureType, string detail) =>
      new(outcome, failureType: failureType, detail: detail);

   internal static TransportResponse HandlerFailed(Exception exception) =>
      HandlerFailed(exception.GetType().FullName!, exception.ToString(), exception.Message);

   internal static TransportResponse HandlerFailed(string failureType, string detail, string? failureMessage) =>
      new(TransportOutcome.HandlerFailed, failureType: failureType, detail: detail, failureMessage: failureMessage ?? "");

   internal static TransportResponse RejectedAwaitingPredecessor(string failureType, string detail, long lastAdmittedSequenceNumber) =>
      new(TransportOutcome.RejectedAwaitingPredecessor, failureType: failureType, detail: detail, lastAdmittedSequenceNumber: lastAdmittedSequenceNumber);

   const string EncodingFailed = "The receiver could not encode its result or failure details as UTF-8 (EncoderFallbackException).";

   internal TFrame Encode<TFrame>(Func<TransportResponse, TFrame> encode)
   {
      try { return encode(this); }
      catch(EncoderFallbackException)
      {
         //Typermedia prepares its result before the commit. So if a successful response unexpectedly can't be encoded this late,
         //nothing proves that the transaction was rolled back, and the outcome is unknown. A response that already reports a
         //failure retains its outcome, even if its description can't be encoded.
         var outcome = Outcome == TransportOutcome.Success ? TransportOutcome.OutcomeUnknown : Outcome;
         return encode(new TransportResponse(outcome, failureType: typeof(EncoderFallbackException).FullName!,
                                             detail: EncodingFailed,
                                             failureMessage: FailureMessage == null ? null : EncodingFailed,
                                             lastAdmittedSequenceNumber: LastAdmittedSequenceNumber));
      }
   }

   internal string GetResult(TransportRequest request, string address)
   {
      if(Outcome == TransportOutcome.Success) return Payload;

      var details = $"""
                     Address: {address}
                     Kind: {request.Kind}
                     Type: {request.PayloadTypeIdString}
                     Outcome: {Outcome}
                     Exception Type: {FailureType}
                     Exception: {Detail}
                     """;
      Exception failure = Outcome switch
      {
         TransportOutcome.HandlerFailed           => new TessageHandlerFailedException(details, originalExceptionType: FailureType, originalExceptionMessage: FailureMessage._assert().NotNull()),
         TransportOutcome.StoppingBeforeExecution => new EndpointStoppingBeforeExecutionException(details),
         TransportOutcome.ExpiredBeforeExecution  => new TessageNotExecutedException(details, new TimeoutException("The deadline expired before execution.")),
         TransportOutcome.RejectedBeforeExecution  => new TessageNotExecutedException(details),
         TransportOutcome.RejectedAwaitingPredecessor => new DeliveryRejectedAwaitingPredecessorException(details, LastAdmittedSequenceNumber._assert().NotNull().Value),
         TransportOutcome.OutcomeUnknown          => new TessageOutcomeUnknownException(details, FailureType == DeadlineExpired ? new TimeoutException(Detail) : null),
         _                                        => throw new InvalidDataException($"Unsupported transport outcome {Outcome}.")
      };
      throw new PeerExchangeFailedException(failure);
   }
}