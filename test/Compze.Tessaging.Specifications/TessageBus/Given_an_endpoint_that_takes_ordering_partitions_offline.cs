using Compze.Must;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.TessageBus;

public abstract class Given_an_endpoint_that_takes_ordering_partitions_offline : PartitionedHandlingOrderFixture
{
   public class when_a_partition_is_offline_and_steps_of_it_of_another_partition_and_with_no_key_are_sent
      : Given_an_endpoint_that_takes_ordering_partitions_offline
   {
      IReadOnlyList<int> _handledNumbersWhileOffline = [];
      int _stepHandlingAttemptCountWhileOffline;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         TakeOffline("A");
         await SendInUnitOfWorkAsync(new KeyedStep(1, "A"), new KeyedStep(2, key: null), new KeyedStep(3, "A"), new KeyedStep(4, "B"));
         await Host.AwaitNoTessagesInFlightAsync();
         _handledNumbersWhileOffline = HandledNumbers;
         _stepHandlingAttemptCountWhileOffline = GetHandlingAttemptCount(1) + GetHandlingAttemptCount(3);
         BringOnline("A");
         await AwaitHandledCountAsync(4);
      }

      [PCT] public void the_steps_with_no_key_and_of_the_other_partition_are_handled_while_it_is_offline() =>
         _handledNumbersWhileOffline.Must().SequenceEqual([2, 4]);

      [PCT] public void its_steps_are_not_handled_while_it_is_offline() => _stepHandlingAttemptCountWhileOffline.Must().Be(0);

      [PCT] public void once_it_is_back_online_its_steps_are_handled_after_them_in_the_order_they_were_sent() =>
         HandledNumbers.Must().SequenceEqual([2, 4, 1, 3]);
   }

   public class when_a_partitions_step_is_being_handled_with_steps_of_it_behind_it_as_it_goes_offline_and_more_are_sent
      : Given_an_endpoint_that_takes_ordering_partitions_offline
   {
      IReadOnlyList<int> _handledNumbersWhileOffline = [];

      protected override async Task InitializeAsyncInternal()
      {
         BlockHandler(1);
         await base.InitializeAsyncInternal();
         await SendInUnitOfWorkAsync(new KeyedStep(1, "A"), new KeyedStep(2, "A"), new KeyedStep(3, "A"));
         await AwaitBlockedHandlerAsync();
         TakeOffline("A");
         await SendInUnitOfWorkAsync(new KeyedStep(4, "A"), new KeyedStep(5, key: null));
         ReleaseBlockedHandlers();
         await Host.AwaitNoTessagesInFlightAsync();
         _handledNumbersWhileOffline = HandledNumbers;
         BringOnline("A");
         await AwaitHandledCountAsync(5);
      }

      [PCT] public void the_step_being_handled_as_it_went_offline_is_handled_and_then_the_step_with_no_key() =>
         _handledNumbersWhileOffline.Must().SequenceEqual([1, 5]);

      [PCT] public void once_it_is_back_online_its_steps_held_and_sent_while_it_was_offline_are_handled_in_the_order_they_were_sent() =>
         HandledNumbers.Must().SequenceEqual([1, 5, 2, 3, 4]);
   }

   public class when_a_partitions_step_is_being_handled_as_it_goes_offline_and_the_handling_attempt_fails
      : Given_an_endpoint_that_takes_ordering_partitions_offline
   {
      IReadOnlyList<int> _handledNumbersWhileOffline = [];
      int _handlingAttemptCountWhileOffline;

      protected override async Task InitializeAsyncInternal()
      {
         BlockHandler(1);
         FailInitialHandlingAttempts(1, failureCount: 2);
         await base.InitializeAsyncInternal();
         await SendInUnitOfWorkAsync(new KeyedStep(1, "A"), new KeyedStep(2, key: null));
         await AwaitBlockedHandlerAsync();
         TakeOffline("A");
         ReleaseBlockedHandlers();
         await Host.AwaitNoTessagesInFlightAsync();
         _handledNumbersWhileOffline = HandledNumbers;
         _handlingAttemptCountWhileOffline = GetHandlingAttemptCount(1);
         //Longer than the retry timeout. That has no effect, because the time that a step is held offline doesn't count.
         AdvanceClock(TimeSpan.FromMinutes(10));
         BringOnline("A");
         await AwaitHandledCountAsync(2);
      }

      [PCT] public void the_step_is_held_and_the_step_with_no_key_behind_it_is_handled() => _handledNumbersWhileOffline.Must().SequenceEqual([2]);

      [PCT] public void the_step_is_not_retried_while_its_partition_is_offline() => _handlingAttemptCountWhileOffline.Must().Be(1);

      [PCT] public void once_its_partition_is_back_online_it_is_retried_until_it_is_handled_the_time_it_was_held_not_counted_toward_giving_up() =>
         HandledNumbers.Must().SequenceEqual([2, 1]);

      [PCT] public void it_has_three_handling_attempts() => GetHandlingAttemptCount(1).Must().Be(3);
   }

   public class when_a_partitions_step_has_failed_three_handling_attempts_as_the_partition_goes_offline
      : Given_an_endpoint_that_takes_ordering_partitions_offline
   {
      IReadOnlyList<int> _handledNumbersWhileOffline = [];
      int _handlingAttemptCountWhileOffline;

      protected override async Task InitializeAsyncInternal()
      {
         //The inbox makes three immediate handling attempts and then waits for a second, which never passes on the endpoint's
         //clock here. The partition goes offline while the failure of the third handling attempt is recorded, or while the step
         //waits.
         FailInitialHandlingAttempts(1, failureCount: 3);
         await base.InitializeAsyncInternal();
         await SendInUnitOfWorkAsync(new KeyedStep(1, "A"), new KeyedStep(2, key: null));
         await AwaitFailedHandlingAttemptsAsync(3);
         TakeOffline("A");
         await Host.AwaitNoTessagesInFlightAsync();
         _handledNumbersWhileOffline = HandledNumbers;
         _handlingAttemptCountWhileOffline = GetHandlingAttemptCount(1);
         BringOnline("A");
         await AwaitHandledCountAsync(2);
      }

      [PCT] public void it_is_held_and_the_step_with_no_key_behind_it_is_handled() => _handledNumbersWhileOffline.Must().SequenceEqual([2]);

      [PCT] public void it_is_not_retried_while_its_partition_is_offline() => _handlingAttemptCountWhileOffline.Must().Be(3);

      [PCT] public void once_its_partition_is_back_online_it_is_handled_with_no_further_wait() => HandledNumbers.Must().SequenceEqual([2, 1]);
   }

   public class when_a_partitions_tommand_waits_to_be_retried_as_the_partition_goes_offline
      : Given_an_endpoint_that_takes_ordering_partitions_offline
   {
      IReadOnlyList<int> _handledNumbersWhileOffline = [];
      int _handlingAttemptCountWhileOffline;

      protected override async Task InitializeAsyncInternal()
      {
         FailInitialHandlingAttempts(1, failureCount: 1);
         await base.InitializeAsyncInternal();
         await SendInUnitOfWorkAsync(new KeyedOutsideStep(1, "A"), new KeyedOutsideStep(2, "B"), new KeyedStep(3, key: null));
         //Handling attempts run one at a time, so once a tommand has been handled, the first one is waiting to be retried.
         await AwaitHandledCountAsync(1);
         TakeOffline("A");
         await Host.AwaitNoTessagesInFlightAsync();
         _handledNumbersWhileOffline = HandledNumbers;
         AdvanceClockToTommandRetry();
         _handlingAttemptCountWhileOffline = GetHandlingAttemptCount(1);
         BringOnline("A");
         await AwaitHandledCountAsync(3);
      }

      [PCT] public void its_wait_ends_and_the_step_with_no_key_behind_it_is_handled() => _handledNumbersWhileOffline.Must().SequenceEqual([2, 3]);

      [PCT] public void it_is_not_retried_while_its_partition_is_offline() => _handlingAttemptCountWhileOffline.Must().Be(1);

      [PCT] public void once_its_partition_is_back_online_it_is_handled() => HandledNumbers.Must().SequenceEqual([2, 3, 1]);
   }

   public class when_the_endpoint_restarts_with_a_partitions_step_held_and_takes_the_partition_offline_as_it_is_claimed
      : Given_an_endpoint_that_takes_ordering_partitions_offline
   {
      IReadOnlyList<int> _handledNumbersWhileOffline = [];
      int _handlingAttemptCountWhileOffline;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         TakeOffline("A");
         await SendInUnitOfWorkAsync(new KeyedStep(1, "A"), new KeyedStep(2, key: null));
         await Host.AwaitNoTessagesInFlightAsync();
         await StopEndpointAsync();
         await RestartEndpointAsync();
         await SendInUnitOfWorkAsync(new KeyedStep(3, key: null));
         await Host.AwaitNoTessagesInFlightAsync();
         _handledNumbersWhileOffline = HandledNumbers;
         _handlingAttemptCountWhileOffline = GetHandlingAttemptCount(1);
         BringOnline("A");
         await AwaitHandledCountAsync(3);
      }

      [PCT] public void after_the_start_the_step_is_held_and_the_step_with_no_key_sent_after_it_is_handled() =>
         _handledNumbersWhileOffline.Must().SequenceEqual([2, 3]);

      [PCT] public void it_is_not_handled_while_its_partition_is_offline() => _handlingAttemptCountWhileOffline.Must().Be(0);

      [PCT] public void once_its_partition_is_back_online_it_is_handled() => HandledNumbers.Must().SequenceEqual([2, 3, 1]);
   }
}
