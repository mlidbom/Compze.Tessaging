using Compze.Must;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Administration.RemovedTypes;

public class Given_a_sender_restarted_without_the_type_of_a_tevent_that_only_one_of_its_receivers_has_received : RestartedSenderSpecification
{
   RejectedStart _rejectedStart = null!;

   protected override async Task InitializeAsyncInternal()
   {
      await StartAsync(AvailableTypes.All);
      await OtherReceiver.StopAsync();
      await PublishAsync(Number(1));
      (await Receiver.AwaitNextHandledAsync(1)).Must().SequenceEqual(["tevent 1"]);
      await AwaitDeliveriesRemainingAfterCleanupAsync(Receiver, "1 received"); //The Sender has recorded that the Receiver received it.
      //The next tevent must wait for the Receiver, so that the outbox retains the delivery before it. If the Receiver received
      //this tevent too, the cleanup could delete that delivery at any moment.
      await Receiver.StopAsync();
      await PublishAsync(Guest("Ada"));
      _rejectedStart = await CaptureRejectedStartAsync(AvailableTypes.Tapi);
   }

   [PCT] public void the_failure_says_that_it_waits_for_the_receiver_that_has_not_received_it() => _rejectedStart.Message.Must().Contain($": 1 to the endpoint {OtherReceiver.Id}{Environment.NewLine}");
   [PCT] public void the_failure_does_not_say_that_it_waits_for_the_receiver_that_has() => _rejectedStart.Message.Must().NotContain("to the endpoint Receiver");

   public class when_the_sql_of_the_failure_has_been_executed_and_the_sender_restarted : Given_a_sender_restarted_without_the_type_of_a_tevent_that_only_one_of_its_receivers_has_received
   {
      IReadOnlyList<int> _deletedRows = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _deletedRows = _rejectedStart.ExecuteDeletionSql(Database);
         await StartAsync(AvailableTypes.Tapi);
         await PublishAsync(Guest("Grace"));
      }

      [PCT] public void the_sql_deleted_only_the_delivery_that_waited() => _deletedRows.Must().SequenceEqual([1, 0]);
      [PCT] public async Task the_receiver_that_had_received_it_receives_what_follows_in_order() => (await Receiver.AwaitNextHandledAsync(2)).Must().SequenceEqual(["Ada", "Grace"]);
      [PCT] public async Task the_receiver_that_had_not_receives_what_follows_in_order() => (await OtherReceiver.AwaitNextHandledAsync(2)).Must().SequenceEqual(["Ada", "Grace"]);
   }
}
