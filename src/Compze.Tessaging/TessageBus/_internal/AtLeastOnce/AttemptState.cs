using Compze.Tessaging.Administration;
using Compze.Tessaging.TessageBus.AtLeastOnce;

namespace Compze.Tessaging.TessageBus._internal.AtLeastOnce;

sealed class AttemptState(int number, Guid generation, Phase phase, int failedHandlingAttempts, TimeSpan failingDuration,
                          DateTime? retryDueUtc = null, DateTime? lastFailureUtc = null, bool lastFailureWasTimeout = false,
                          string? exceptionType = null, string? message = null, string? stackTrace = null)
{
   internal int Number { get; } = number;

   internal Guid Generation { get; } = generation;

   internal Phase Phase { get; } = phase;
   internal int FailedHandlingAttempts { get; } = failedHandlingAttempts;

   internal TimeSpan FailingDuration { get; } = failingDuration;

   internal DateTime? RetryDueUtc { get; } = retryDueUtc;

   internal DateTime? LastFailureUtc { get; } = lastFailureUtc;

   internal bool LastFailureWasTimeout { get; } = lastFailureWasTimeout;

   internal string? ExceptionType { get; } = exceptionType;

   internal string? Message { get; } = message;

   internal string? StackTrace { get; } = stackTrace;

   internal static AttemptState Start(Guid generation, AttemptState? previous) =>
      previous == null
         ? new(1, generation, Phase.Started, 0, TimeSpan.Zero)
         : new(previous.Number + 1, generation, Phase.Started, previous.FailedHandlingAttempts, previous.FailingDurationAtNextAttempt,
               lastFailureUtc: previous.LastFailureUtc, lastFailureWasTimeout: previous.LastFailureWasTimeout,
               exceptionType: previous.ExceptionType, message: previous.Message, stackTrace: previous.StackTrace);

   TimeSpan FailingDurationAtNextAttempt => FailingDuration + (Phase == Phase.Retry ? RetryDueUtc!.Value - LastFailureUtc!.Value : TimeSpan.Zero);

   internal AttemptState WithFailure(HandlingFailure failure, TimeSpan elapsed, DateTime utc, bool timedOut) =>
      new(Number, Generation, Phase.AwaitingPolicy, FailedHandlingAttempts + 1, FailingDuration + elapsed, lastFailureUtc: utc, lastFailureWasTimeout: timedOut,
          exceptionType: failure.ExceptionType, message: failure.Message, stackTrace: failure.StackTrace);

   internal AttemptState RetryAfter(TimeSpan delay) =>
      new(Number, Generation, Phase.Retry, FailedHandlingAttempts, FailingDuration, LastFailureUtc!.Value + delay, LastFailureUtc, LastFailureWasTimeout, ExceptionType, Message, StackTrace);

   internal bool IsSameTransitionAs(AttemptState? other) =>
      other != null && Generation == other.Generation && Number == other.Number && Phase == other.Phase;

   internal HandlingFailure LastFailure => new(ExceptionType!, Message!, StackTrace!);
   internal IFailedTommandHandlingAttempt CreateFailedAttempt(TessageId id) => new FailedAttempt(new TommandHandlingAttemptId(id, Number), this);

   sealed class FailedAttempt(TommandHandlingAttemptId id, AttemptState state) : IFailedTommandHandlingAttempt
   {
      public TommandHandlingAttemptId Id { get; } = id;
      public int FailedHandlingAttempts { get; } = state.FailedHandlingAttempts;
      public TimeSpan FailingDuration { get; } = state.FailingDuration;
      public bool TimedOut { get; } = state.LastFailureWasTimeout;
      public HandlingFailure Failure { get; } = state.LastFailure;
   }
}
