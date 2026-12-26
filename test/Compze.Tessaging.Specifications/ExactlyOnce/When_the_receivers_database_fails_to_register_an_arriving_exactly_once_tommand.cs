using System.Text.RegularExpressions;
using Compze.Must;
using Compze.SystemBX;
using Compze.Tests.Infrastructure.Sql;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public class When_the_receivers_database_fails_to_register_an_arriving_exactly_once_tommand() : ExactlyOnceSenderAndReceiverSpecification(null)
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(30);

   TaskStatus _receiverStoppedTaskStatus;
   IReadOnlyList<string> _receiverFailureMessages = [];
   IReadOnlyList<int> _tommandsHandledBeforeRestart = [];

   protected override async Task InitializeAsyncInternal()
   {
      await StartHostAsync();
      using(InjectedDatabaseCommandFailure.FailNextCommand(ReceiverDatabase, sql => Regex.IsMatch(sql, @"INSERT INTO \w+_InboxTessages\b")))
      {
         //Sent in one unit of work, so that the second tommand is in the Sender's outbox before the first can stop the Receiver,
         //and thereby the host.
         await SendInUnitOfWorkAsync(1, 2);
         await AwaitReceiverStopOrConditionAsync(() => HandledTommandNumbers.Count == 2, TestTimeout);
      }

      _receiverStoppedTaskStatus = Receiver.Stopped.Status;
      _receiverFailureMessages = ReceiverFailureMessages;
      _tommandsHandledBeforeRestart = HandledTommandNumbers;

      await DisposeHostWithoutAwaitingTessagesInFlightAsync();
      await StartHostAsync();
      await HandledGate.AwaitPassedThroughCountEqualToAsync(2, timeout: WaitTimeout.Seconds(30));
      //Disposes the host only when no tessages are in flight, so that a tommand that is delivered again and handled twice is
      //detected.
      await DisposeHostAsync();
   }

   [PCT] public void the_receivers_Stopped_task_faults() => _receiverStoppedTaskStatus.Must().Be(TaskStatus.Faulted);

   [PCT] public void the_fault_says_the_receiver_could_not_register_the_first_tommand() =>
      _receiverFailureMessages.Must().Satisfy(messages => messages.Any(it => it.ContainsOrdinal("could not register") && it.ContainsOrdinal(GetTommandId(1).ToString())));

   [PCT] public void the_fault_carries_the_error_the_database_returned() =>
      _receiverFailureMessages.Must().Satisfy(messages => messages.Any(it => it.ContainsOrdinal(InjectedDatabaseCommandFailure.MissingTable)));

   [PCT] public void the_receiver_handles_neither_tommand_before_it_is_started_again() => _tommandsHandledBeforeRestart.Must().BeEmpty();

   [PCT] public void started_again_the_receiver_handles_both_tommands_once_each_in_the_order_they_were_sent() =>
      HandledTommandNumbers.Must().SequenceEqual([1, 2]);
}
