using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging._internal.Transport;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._internal.SqlLayer;

sealed class InboxBatch
{
   internal IReadOnlyList<(TessageId Id, TypeId Type, string Body, DeliveryStreamPosition Position)> Rows { get; }
   internal EndpointId Sender => Rows[0].Position.SenderEndpointId;
   internal long Predecessor => Rows[0].Position.PredecessorSequenceNumber;
   internal long First => Rows[0].Position.SequenceNumber;
   internal long Last => Rows[^1].Position.SequenceNumber;

   internal InboxBatch(IReadOnlyList<(TessageId Id, TypeId Type, string Body, DeliveryStreamPosition Position)> rows)
   {
      Rows = rows;
      Argument.Assert(rows.Count > 0);
      Argument.Assert(Predecessor >= 0 && Predecessor < First);
      for(var index = 1; index < rows.Count; index++)
      {
         var position = rows[index].Position;
         Argument.Assert(position.SenderEndpointId == Sender);
         Argument.Assert(position.SequenceNumber == checked(First + index));
         Argument.Assert(position.PredecessorSequenceNumber == rows[index - 1].Position.SequenceNumber);
      }
   }

   internal Admission VerifyAdmission(long previousMark, int inserted)
   {
      var mark = previousMark;
      var admitted = 0;
      foreach(var row in Rows)
      {
         if(row.Position.SequenceNumber <= mark) continue;
         if(row.Position.PredecessorSequenceNumber != mark)
         {
            State.Assert(admitted == 0 && inserted == 0);
            return new Admission(0, rejectedAt: mark);
         }
         mark = row.Position.SequenceNumber;
         admitted++;
      }

      State.Assert(inserted == admitted, $"The inbox stored {inserted} of the {Rows.Count} tessages in a batch from the sender {Sender}, but it should have stored {admitted}: those after sequence number {previousMark}.");
      return new Admission(admitted, rejectedAt: null);
   }

   internal sealed class Admission(int newTessages, long? rejectedAt)
   {
      internal int NewTessages { get; } = newTessages;
      internal long? RejectedAt { get; } = rejectedAt;
   }
}
