using Compze.Internals.Contracts;
using Compze.Tessaging._private.SqlLayer;
using Compze.Threading.Tasks;
using Compze.Internals.TransactionsBX;
using Compze.Internals.Sql.Common.Commands;
using Compze.Internals.Sql.MySql.Commands;
using Compze.Tessaging._internal.SqlLayer;
using TessageTable = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.InboxTessageDatabaseSchemaStrings;
using Admissions = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.InboxDeliveryStreamAdmissionsSchemaStrings;

namespace Compze.Tessaging.MySql._private;

partial class MySqlInboxSqlLayer
{
   public async Task<InboxBatch.Admission> AdmitAsync(InboxBatch batch)
   {
      //Intern the type ids before opening the connection, because a cache miss can require a separate connection.
      var types = batch.Rows.Select(it => _typeIdInterner.GetOrInternId(it.Type)).ToArray();
      return await TransactionScopeBX.ExecuteAsync(() => _connectionFactory.UseReaderAsync(command =>
      {
         command.SetCommandText(AdmissionSql(batch.Rows.Count))
                .AddParameter("Sender", batch.Sender.Value)
                .AddParameter("Predecessor", batch.Predecessor)
                .AddParameter("First", batch.First)
                .AddParameter("Last", batch.Last);
         for(var index = 0; index < batch.Rows.Count; index++)
         {
            var row = batch.Rows[index];
            command.AddParameter($"Id_{index}", row.Id.Value)
                   .AddParameter($"Type_{index}", types[index])
                   .AddParameter($"Position_{index}", row.Position.SequenceNumber)
                   .AddMediumTextParameter($"Body_{index}", row.Body);
         }
      }, async reader =>
      {
         var previous = await reader.ReadAsync().caf() ? reader.GetInt64(0) : 0;
         Contract.State.Assert(await reader.NextResultAsync().caf());
         Contract.State.Assert(await reader.ReadAsync().caf());
         var inserted = reader.GetInt32(0);
         Contract.State.Assert(await reader.NextResultAsync().caf());
         Contract.State.Assert(await reader.ReadAsync().caf());
         Contract.State.Assert(reader.GetInt32(0) == (inserted > 0 ? 1 : 0));
         return batch.VerifyAdmission(previous, inserted);
      }, CancellationToken.None)).caf();
   }

   string AdmissionSql(int count)
   {
      //performance: On MySQL, a delivery from another endpoint can wait here while a unit of work that sent the endpoint itself a tommand
      //   commits. That unit of work holds a gap lock at the row of the endpoint's own stream in the admissions table. The first delivery of
      //   a new sender waits for it, and later ones sometimes do (observed 2026-12-18). PostgreSQL and SQL Server don't wait. In production,
      //   the wait is as long as one commit. A specification that blocks such a commit also blocks these deliveries.
      var rows = Enumerable.Range(0, count).Select(index => $"SELECT @Id_{index} AS id, @Type_{index} AS type_id, @Position_{index} AS sequence_number, @Body_{index} AS body");
      var canAdvance = $"({Admissions.LastAdmittedSequenceNumber} = @Predecessor OR ({Admissions.LastAdmittedSequenceNumber} >= @First AND {Admissions.LastAdmittedSequenceNumber} < @Last))";
      return $"""
              INSERT INTO {_tables.InboxDeliveryStreamAdmissions} ({Admissions.SenderEndpointId}, {Admissions.LastAdmittedSequenceNumber})
                  SELECT @Sender, 0 FROM DUAL WHERE @Predecessor = 0
              ON DUPLICATE KEY UPDATE {Admissions.LastAdmittedSequenceNumber} = {Admissions.LastAdmittedSequenceNumber};

              SELECT {Admissions.LastAdmittedSequenceNumber} FROM {_tables.InboxDeliveryStreamAdmissions}
              WHERE {Admissions.SenderEndpointId} = @Sender FOR UPDATE;

              INSERT INTO {_tables.InboxTessages}
                          ({TessageTable.TessageId}, {TessageTable.TypeId}, {TessageTable.SenderEndpointId}, {TessageTable.DeliveryStreamSequenceNumber}, {TessageTable.Body}, {TessageTable.Status})
                  SELECT batch.id, batch.type_id, @Sender, batch.sequence_number, batch.body, {(int)InboxTessageStatus.UnHandled}
                  FROM ({string.Join(" UNION ALL ", rows)}) AS batch
                  CROSS JOIN {_tables.InboxDeliveryStreamAdmissions}
                  WHERE {Admissions.SenderEndpointId} = @Sender AND {canAdvance}
                    AND batch.sequence_number > {Admissions.LastAdmittedSequenceNumber}
                  ORDER BY batch.sequence_number;
              SELECT ROW_COUNT();

              UPDATE {_tables.InboxDeliveryStreamAdmissions}
                  SET {Admissions.LastAdmittedSequenceNumber} = @Last
              WHERE {Admissions.SenderEndpointId} = @Sender AND {canAdvance};
              SELECT ROW_COUNT();
              """;
   }
}
