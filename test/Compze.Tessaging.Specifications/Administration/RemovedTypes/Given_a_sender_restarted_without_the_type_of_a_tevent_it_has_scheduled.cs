using Compze.DependencyInjection;
using Compze.Internals.Sql.Common.Commands;
using Compze.Must;
using Compze.Tessaging.Specifications.ExactlyOnce;
using Compze.Tests.Infrastructure.XUnit;
using Compze.TypeIdentifiers;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Administration.RemovedTypes;

public class Given_a_sender_restarted_without_the_type_of_a_tevent_it_has_scheduled : RestartedSenderSpecification
{
   RejectedStart _rejectedStart = null!;

   protected override async Task InitializeAsyncInternal()
   {
      await StartAsync(AvailableTypes.All);
      await ScheduleAsync(Number(1), days: 1);
      await ScheduleAsync(Guest("Ada"), days: 2);
      OnBeforeRejectedStart();
      _rejectedStart = await CaptureRejectedStartAsync(AvailableTypes.Tapi);
   }

   protected virtual void OnBeforeRejectedStart() {}

   [PCT] public void the_failure_names_the_type_with_how_many_tevents_of_it_are_scheduled() =>
      _rejectedStart.Message.Must().Contain($"Scheduled tevents to publish:{Environment.NewLine}- {typeof(NumberedExactlyOnceTevent).FullName}: 1{Environment.NewLine}{Environment.NewLine}");

   public class when_the_sender_is_restarted_with_the_type_again : Given_a_sender_restarted_without_the_type_of_a_tevent_it_has_scheduled
   {
      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await StartAsync(AvailableTypes.All);
         AdvanceSenderClock(days: 1);
      }

      [PCT] public async Task it_publishes_the_tevent_once_it_is_due() => (await Receiver.AwaitNextHandledAsync(1)).Must().SequenceEqual(["tevent 1"]);
   }

   public class when_the_sql_of_the_failure_has_been_executed_and_the_sender_restarted : Given_a_sender_restarted_without_the_type_of_a_tevent_it_has_scheduled
   {
      IReadOnlyList<int> _deletedRows = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _deletedRows = _rejectedStart.ExecuteDeletionSql(Database);
         await StartAsync(AvailableTypes.Tapi);
         AdvanceSenderClock(days: 2);
      }

      [PCT] public void the_sql_deleted_the_scheduled_tevent() => _deletedRows.Must().SequenceEqual([1]);
      [PCT] public async Task the_sender_publishes_the_tevent_of_the_other_type_once_it_is_due() => (await Receiver.AwaitNextHandledAsync(1)).Must().SequenceEqual(["Ada"]);
   }

   public class when_the_database_has_no_name_of_the_type : Given_a_sender_restarted_without_the_type_of_a_tevent_it_has_scheduled
   {
      string _typeId = null!;

      protected override void OnBeforeRejectedStart()
      {
         _typeId = Sender.ServiceLocator.Resolve<ITypeMap>().GetId(typeof(NumberedExactlyOnceTevent)).CanonicalString;
         using var connection = Database.OpenConnection();
         using var command = connection.CreateCommand();
         command.SetCommandText($"UPDATE TypeStrings SET TypeString = '{Guid.NewGuid()}, 0' WHERE TypeString = '{_typeId}'").ExecuteNonQuery().Must().Be(1);
      }

      [PCT] public void the_failure_gives_the_types_id_instead() =>
         _rejectedStart.Message.Must().Contain($"- The type that the earlier version's type mappings map to the ID '{_typeId}': 1{Environment.NewLine}");
   }
}
