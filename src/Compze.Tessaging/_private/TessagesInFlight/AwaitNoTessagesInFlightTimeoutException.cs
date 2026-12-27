using System.Globalization;
using System.Text;
using Compze.Tessaging.Endpoints;
using Compze.Threading.Exceptions;
using Compze.Tessaging._internal.TessagesInFlight;

namespace Compze.Tessaging._private.TessagesInFlight;

class AwaitNoTessagesInFlightTimeoutException(ConditionWaitTimeoutException innerException, IReadOnlyList<TessagesInFlightTracker.InFlightTessage> tessagesInFlight, IReadOnlyDictionary<string, int> pendingObservations, int pendingBacklogLoads, int pendingOutboxNumberingRounds,
                                               IReadOnlyList<EndpointId> pendingConnectionPeerIds)
   : Exception(FormatMessage(tessagesInFlight, pendingObservations, pendingBacklogLoads, pendingOutboxNumberingRounds, pendingConnectionPeerIds), innerException)
{
   static string FormatMessage(IReadOnlyList<TessagesInFlightTracker.InFlightTessage> tessagesInFlight, IReadOnlyDictionary<string, int> pendingObservations, int pendingBacklogLoads, int pendingOutboxNumberingRounds,
                               IReadOnlyList<EndpointId> pendingConnectionPeerIds)
   {
      var sb = new StringBuilder();
      sb.AppendLine("AwaitNoTessagesInFlightAsync timed out.");
      if(pendingBacklogLoads != 0) sb.AppendLine(CultureInfo.InvariantCulture, $"Exactly-once backlogs still being loaded: {pendingBacklogLoads}");
      if(pendingOutboxNumberingRounds != 0) sb.AppendLine(CultureInfo.InvariantCulture, $"Outbox numbering rounds that have not completed: {pendingOutboxNumberingRounds}");
      if(pendingConnectionPeerIds.Count != 0) sb.AppendLine(CultureInfo.InvariantCulture, $"Connections to these peers are still being installed: {string.Join(", ", pendingConnectionPeerIds)}");

      sb.Append(CultureInfo.InvariantCulture,
                $"""

                 ========== TESSAGES IN FLIGHT ({tessagesInFlight.Count}) ==========
                 """);

      foreach(var tessage in tessagesInFlight)
      {
         sb.AppendLine(CultureInfo.InvariantCulture,
                       $"""

                        --- TessageId: {tessage.TessageId} ---
                        Type: {tessage.TypeName}
                        """);
         var tier = tessage.IsBestEffort ? "best-effort" : "exactly-once";
         foreach(var (receiverId, pendingDelivery) in tessage.PendingDeliveries)
            sb.AppendLine(CultureInfo.InvariantCulture, $"Held by its sender's {tier} delivery stream to {receiverId}, {pendingDelivery.Describe(tessage.TessageId)}");
         foreach(var (endpointId, pendingHandler) in tessage.PendingHandlers)
            sb.AppendLine(CultureInfo.InvariantCulture, $"To be handled by {endpointId}, {pendingHandler.Describe(tessage.TessageId)}");
         sb.AppendLine(CultureInfo.InvariantCulture,
                       $"""
                        Body:
                        {tessage.Body}
                        """);
         foreach(var (endpointId, exception) in tessage.LastHandlingAttemptFailures)
            sb.AppendLine(CultureInfo.InvariantCulture,
                          $"""
                           Being retried in {endpointId} after a handling attempt failed with:
                           {exception}
                           """);
      }

      if(pendingObservations.Count > 0)
      {
         sb.AppendLine(CultureInfo.InvariantCulture,
                       $"""

                        ========== PENDING TEVENT OBSERVATIONS ({pendingObservations.Values.Sum()}) ==========
                        """);
         foreach(var pendingObservation in pendingObservations)
         {
            sb.AppendLine(CultureInfo.InvariantCulture, $"{pendingObservation.Key}: {pendingObservation.Value} queued but not yet dispatched");
         }
      }

      return sb.ToString();
   }
}
