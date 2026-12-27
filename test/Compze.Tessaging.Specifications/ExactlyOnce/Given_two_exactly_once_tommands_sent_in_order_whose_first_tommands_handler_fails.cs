using System.Diagnostics;
using Compze.Must;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public abstract class Given_two_exactly_once_tommands_sent_in_order_whose_first_tommands_handler_fails : ExactlyOnceSenderAndReceiverSpecification
{
   static readonly WaitTimeout HandlingTimeout = WaitTimeout.Seconds(30);

   readonly bool _isFirstTommandHandled;
   readonly int _expectedHandledCount;
   AggregateException? _hostDisposalException;
   string? _firstTommandFailureMessage;

   long _firstTommandSentAt;

   protected Given_two_exactly_once_tommands_sent_in_order_whose_first_tommands_handler_fails(RetryPolicy? receiverRetryPolicy, int failedHandlingAttemptCount, bool isFirstTommandHandled) : base(receiverRetryPolicy)
   {
      FirstTommandFailureCount = failedHandlingAttemptCount;
      _isFirstTommandHandled = isFirstTommandHandled;
      _expectedHandledCount = isFirstTommandHandled ? 2 : 1;
   }

   protected override async Task InitializeAsyncInternal()
   {
      await StartHostAsync();
      _firstTommandSentAt = Stopwatch.GetTimestamp();
      await SendAsync(1);
      await SendAsync(2);
      await HandledGate.AwaitPassedThroughCountEqualToAsync(_expectedHandledCount, timeout: HandlingTimeout);
      if(!_isFirstTommandHandled) _firstTommandFailureMessage = await GetTommandFailureMessageAsync();
      _hostDisposalException = await DisposeHostAsync();
   }

   protected AggregateException? HostDisposalException => _hostDisposalException;

   protected string? FirstTommandFailureMessage => _firstTommandFailureMessage;

   protected TimeSpan TimeFromFirstSendToSecondHandling => Stopwatch.GetElapsedTime(_firstTommandSentAt, GetHandledTommand(2).HandledAt);

   public class that_fails_its_first_three_handling_attempts_with_the_default_retry_policy()
      : Given_two_exactly_once_tommands_sent_in_order_whose_first_tommands_handler_fails(receiverRetryPolicy: null, failedHandlingAttemptCount: 3, isFirstTommandHandled: true)
   {
      [PCT] public void the_first_tommand_is_handled_on_its_fourth_handling_attempt() => GetTommandHandlingAttempts(1).Count.Must().Be(4);
      [PCT] public void the_second_tommand_is_handled_after_the_first() => HandledTommandNumbers.Must().SequenceEqual([1, 2]);
      [PCT] public void disposing_the_host_reports_nothing() => HostDisposalException.Must().BeNull();
   }

   public class that_fails_its_first_four_handling_attempts_with_a_retry_policy_that_retries_forever()
      : Given_two_exactly_once_tommands_sent_in_order_whose_first_tommands_handler_fails(RetryPolicy.RetryForever, failedHandlingAttemptCount: 4, isFirstTommandHandled: true)
   {
      [PCT] public void the_first_tommand_is_handled_on_its_fifth_handling_attempt() => GetTommandHandlingAttempts(1).Count.Must().Be(5);
      [PCT] public void the_second_tommand_is_handled_after_the_first() => HandledTommandNumbers.Must().SequenceEqual([1, 2]);
   }

   public class that_keeps_failing_with_a_retry_policy_that_gives_up_after_a_second()
      : Given_two_exactly_once_tommands_sent_in_order_whose_first_tommands_handler_fails(RetryPolicy.GiveUpAfter(TimeSpan.FromSeconds(1)), failedHandlingAttemptCount: int.MaxValue, isFirstTommandHandled: false)
   {
      [PCT] public void only_the_second_tommand_is_handled() => HandledTommandNumbers.Must().SequenceEqual([2]);

      //The time is measured from the first tommand's send, which comes before the endpoint starts to count the failing duration.
      //The start of the first handling attempt would be too late: the endpoint first claims the tommand in the database, which
      //took over 50 milliseconds on MySql in CI. The margin is for the last handling attempt. Its time is calculated and not
      //measured, so it may end slightly early by the stopwatch.
      [PCT] public void the_second_tommand_waits_until_the_first_tommands_handling_has_failed_for_a_second() =>
         TimeFromFirstSendToSecondHandling.Must().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(950));

      [PCT] public void the_first_tommand_has_three_immediate_handling_attempts_and_one_more_after_a_second_of_failure() =>
         GetTommandHandlingAttempts(1).Count.Must().Be(4);

      [PCT] public void the_receiver_marks_the_first_tommand_failed_with_the_failure_of_its_fourth_handling_attempt() =>
         FirstTommandFailureMessage.Must().Be("Intentional failure of handling attempt 4 of tommand 1");

      [PCT] public void disposing_the_host_reports_nothing() => HostDisposalException.Must().BeNull();
   }

   public class that_keeps_failing_with_a_retry_policy_that_gives_up_at_once()
      : Given_two_exactly_once_tommands_sent_in_order_whose_first_tommands_handler_fails(RetryPolicy.GiveUpAfter(TimeSpan.Zero), failedHandlingAttemptCount: int.MaxValue, isFirstTommandHandled: false)
   {
      [PCT] public void the_first_tommand_has_one_handling_attempt() => GetTommandHandlingAttempts(1).Count.Must().Be(1);
      [PCT] public void only_the_second_tommand_is_handled() => HandledTommandNumbers.Must().SequenceEqual([2]);
      [PCT] public void the_receiver_marks_the_first_tommand_failed_with_the_failure_of_its_first_handling_attempt() =>
         FirstTommandFailureMessage.Must().Be("Intentional failure of handling attempt 1 of tommand 1");
      [PCT] public void disposing_the_host_reports_nothing() => HostDisposalException.Must().BeNull();
   }
}
