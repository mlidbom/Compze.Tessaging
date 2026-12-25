using Compze.Internals.Sql.Common.Commands;
using Compze.Must;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Administration.RemovedTypes;

public class When_the_tevents_that_a_sender_has_delivered_are_deleted_from_its_outbox : RestartedSenderSpecification
{
   protected override async Task InitializeAsyncInternal()
   {
      await StartAsync(AvailableTypes.All);
      await PublishAsync(Number(1), Number(2));
      await AwaitNoTessagesInFlightAsync();
      (await Receiver.AwaitNextHandledAsync(2)).Must().SequenceEqual(["tevent 1", "tevent 2"]);
      (await OtherReceiver.AwaitNextHandledAsync(2)).Must().SequenceEqual(["tevent 1", "tevent 2"]);
      await StopHostAsync();

      ClearOutbox();
      await StartAsync(AvailableTypes.Tapi);
      await PublishAsync(Guest("Ada"), Guest("Grace"));
   }

   void ClearOutbox()
   {
      using var connection = Database.OpenConnection();
      using var command = connection.CreateCommand();
      command.SetCommandText("DELETE FROM E1_OutboxTessageDispatching").ExecuteNonQuery().Must().NotBe(0);
      command.SetCommandText("DELETE FROM E1_OutboxTessages").ExecuteNonQuery().Must().NotBe(0);
   }

   [PCT] public async Task the_receiver_receives_what_the_sender_publishes_afterwards_once_and_in_order() =>
      (await Receiver.AwaitNextHandledAsync(2)).Must().SequenceEqual(["Ada", "Grace"]);

   [PCT] public async Task the_other_receiver_receives_what_the_sender_publishes_afterwards_once_and_in_order() =>
      (await OtherReceiver.AwaitNextHandledAsync(2)).Must().SequenceEqual(["Ada", "Grace"]);
}
