using Compze.Must;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Administration.GoneTypes;

///<summary>The Sender publishes a tevent while the OtherReceiver is down. The Receiver receives it. The Sender is then started without its type.</summary>
public class Given_a_sender_restarted_without_the_type_of_a_tevent_that_only_one_of_its_receivers_has_received : RestartedSenderSpecification
{
   RejectedStart _rejectedStart = null!;

   protected override async Task InitializeAsyncInternal()
   {
      await StartAsync(AvailableTypes.All);
      await OtherReceiver.StopAsync();
      await PublishAsync(Number(1));
      (await Receiver.NextHandledAsync(1)).Must().SequenceEqual(["tevent 1"]);
      await AwaitOutboxCleanupLeavingAsync(Receiver, "1 received"); //The Sender has recorded that the Receiver received it.
      //Waits for the Receiver, so the outbox keeps the delivery before it. Once the Receiver had received this one too, the cleanup would delete that one, at any moment.
      await Receiver.StopAsync();
      await PublishAsync(Guest("Ada"));
      _rejectedStart = await StartRejectedAsync(AvailableTypes.Tapi);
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
      [PCT] public async Task the_receiver_that_had_received_it_receives_what_follows_in_order() => (await Receiver.NextHandledAsync(2)).Must().SequenceEqual(["Ada", "Grace"]);
      [PCT] public async Task the_receiver_that_had_not_receives_what_follows_in_order() => (await OtherReceiver.NextHandledAsync(2)).Must().SequenceEqual(["Ada", "Grace"]);
   }
}
