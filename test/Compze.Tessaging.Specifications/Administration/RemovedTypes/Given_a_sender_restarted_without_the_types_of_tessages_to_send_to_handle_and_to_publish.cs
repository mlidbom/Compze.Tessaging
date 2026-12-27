using Compze.Must;
using Compze.Tessaging.Specifications.ExactlyOnce;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Administration.RemovedTypes;

public class Given_a_sender_restarted_without_the_types_of_tessages_to_send_to_handle_and_to_publish : RestartedSenderSpecification
{
   RejectedStart _rejectedStart = null!;

   protected override async Task InitializeAsyncInternal()
   {
      await StartAsync(AvailableTypes.All);
      await Receiver.StopAsync();
      await OtherReceiver.StopAsync();
      await PublishAsync(Number(1));
      await ScheduleAsync(Number(2), days: 1);
      await SendUnhandleableTommandToSenderAsync();
      _rejectedStart = await CaptureRejectedStartAsync(AvailableTypes.Tapi);
   }

   [PCT] public void one_failure_names_them_all() =>
      _rejectedStart.Message.Must().Contain($"""
                                             Tessages to send:
                                             - Compze.Tessaging.TessageBus.PublisherTevent<{typeof(NumberedExactlyOnceTevent).FullName}>: 1 to the endpoint Receiver
                                             - Compze.Tessaging.TessageBus.PublisherTevent<{typeof(NumberedExactlyOnceTevent).FullName}>: 1 to the endpoint {OtherReceiver.Id}

                                             Received tessages to handle:
                                             - Compze.Tessaging.Specifications.Administration.RemovedTypes.Library.ArchiveTommand<Compze.Tessaging.Specifications.Administration.RemovedTypes.Library.Book>: 1

                                             Scheduled tevents to publish:
                                             - {typeof(NumberedExactlyOnceTevent).FullName}: 1

                                             """.ReplaceLineEndings());

   public class when_the_sql_of_the_failure_has_been_executed_and_the_sender_restarted : Given_a_sender_restarted_without_the_types_of_tessages_to_send_to_handle_and_to_publish
   {
      IReadOnlyList<int> _deletedRows = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _deletedRows = _rejectedStart.ExecuteDeletionSql(Database);
         await StartAsync(AvailableTypes.Tapi);
         await PublishAsync(Guest("Ada"));
      }

      [PCT] public void the_sql_deleted_the_two_deliveries_and_their_tessage_the_tommand_and_the_scheduled_tevent() => _deletedRows.Must().SequenceEqual([2, 1, 1, 1]);
      [PCT] public async Task a_receiver_receives_what_the_sender_publishes_afterwards() => (await Receiver.AwaitNextHandledAsync(1)).Must().SequenceEqual(["Ada"]);
   }
}
