using System.Globalization;
using Compze.DbPool;
using Compze.Internals.Sql.Common.Commands;
using Compze.Internals.Testing.Utilities.Awaiting;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tests.Infrastructure.Clock;

namespace Compze.Tessaging.Specifications.ExactlyOnce;

static class StoredDeliveries
{
   static readonly TimeSpan CleanupInterval = TimeSpan.FromSeconds(1);

   extension(IReservedDatabase @this)
   {
      internal IReadOnlyList<string> ReadDeliveriesTo(EndpointId receiver)
      {
         using var connection = @this.OpenConnection();
         using var command = connection.CreateCommand();
         command.SetCommandText($"SELECT DeliveryStreamSequenceNumber, IsReceived, IsStranded FROM E1_OutboxTessageDispatching WHERE EndpointId = '{receiver.Value}' ORDER BY DeliveryStreamSequenceNumber");
         using var reader = command.ExecuteReader();
         var deliveries = new List<string>();
         while(reader.Read()) deliveries.Add($"{Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture)} {DescribeState(isReceived: IsSet(1), isStranded: IsSet(2))}");
         return deliveries;

         bool IsSet(int column) => Convert.ToBoolean(reader.GetValue(column), CultureInfo.InvariantCulture);
      }

      internal async Task AwaitDeliveriesRemainingAfterCleanupAsync(EndpointId receiver, RunningFakeTimeProvider clock, params IReadOnlyList<string> expected)
      {
         try
         {
            await clock.AdvanceUntilCompletedAsync(@this.PollAwaitAsync(it => it.ReadDeliveriesTo(receiver).SequenceEqual(expected)), CleanupInterval);
         }
         catch(PollAwaitTimeoutException)
         {
            @this.ReadDeliveriesTo(receiver).Must().SequenceEqual(expected); //This assertion fails with a message that shows what is stored, which the timeout exception doesn't.
         }
      }
   }

   static string DescribeState(bool isReceived, bool isStranded) => (isReceived, isStranded) switch
   {
      (true, true) => "stranded and received",
      (false, true) => "stranded",
      (true, false) => "received",
      (false, false) => "waiting"
   };
}
