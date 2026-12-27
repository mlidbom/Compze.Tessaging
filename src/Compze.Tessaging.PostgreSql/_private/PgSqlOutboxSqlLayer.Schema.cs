using Compze.Tessaging._internal.SqlLayer;
using Tessage = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.OutboxTessagesDatabaseSchemaStrings;
using Dispatch = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.OutboxTessageDispatchingTableSchemaStrings;
using Counter = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.OutboxDeliveryStreamCountersSchemaStrings;
using Held = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.OutboxHeldTeventsSchemaStrings;
using Closure = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.OutboxHeldTeventTypeClosuresSchemaStrings;

namespace Compze.Tessaging.PostgreSql._private;

partial class PgSqlOutboxSqlLayer
{
   const string PgSqlGuidType = "UUID";

   public static IReadOnlyList<string> SchemaCreationStatements(EndpointTableSet tables) =>
   [
      $"""
       CREATE TABLE IF NOT EXISTS {tables.OutboxTessages}
       (
         {Tessage.GeneratedId}       bigint GENERATED ALWAYS AS IDENTITY NOT NULL,
         {Tessage.TypeId}            int                                 NOT NULL,
         {Tessage.TessageId}         {PgSqlGuidType}                     NOT NULL,
         {Tessage.SerializedTessage} TEXT                                NOT NULL,

         PRIMARY KEY ({Tessage.GeneratedId}),

         CONSTRAINT IX_{tables.OutboxTessages}_Unique_{Tessage.TessageId} UNIQUE ( {Tessage.TessageId} )
       )
       """,
      $"""
       CREATE TABLE  IF NOT EXISTS {tables.OutboxTessageDispatching}
       (
        {Dispatch.TessageId}                    {PgSqlGuidType} NOT NULL,
        {Dispatch.EndpointId}                   {PgSqlGuidType} NOT NULL,
        {Dispatch.DeliveryStreamSequenceNumber} bigint          NULL,
        {Dispatch.IsReceived}                   boolean         NOT NULL,
        {Dispatch.IsStranded}                   boolean         NOT NULL DEFAULT false,
        {Dispatch.RetryCount}                   integer         NOT NULL DEFAULT 0,
        {Dispatch.LastAttemptTime}              timestamptz     NULL,
        {Dispatch.FailureReason}                TEXT            NULL,


        PRIMARY KEY ( {Dispatch.TessageId}, {Dispatch.EndpointId}),
         FOREIGN KEY ({Dispatch.TessageId}) REFERENCES {tables.OutboxTessages} ({Tessage.TessageId}),

         -- One position in a pair's delivery stream is one tessage: the loud backstop for the outbox's numbering.
         CONSTRAINT IX_{tables.Prefix}_OutboxStreamPosition UNIQUE ( {Dispatch.EndpointId}, {Dispatch.DeliveryStreamSequenceNumber} )
       )
       """,
      //The rows that have no sequence number yet. Each numbering round of the outbox reads them.
      $"""
       CREATE INDEX IF NOT EXISTS IX_{tables.Prefix}_OutboxUnnumbered ON {tables.OutboxTessageDispatching} ( {Dispatch.TessageId} )
           WHERE {Dispatch.DeliveryStreamSequenceNumber} IS NULL
       """,
      //One row for each receiving peer: the last sequence number assigned in the delivery stream to it. A numbering round of the
      //outbox advances it when it numbers the committed rows for that peer.
      $"""
       CREATE TABLE IF NOT EXISTS {tables.OutboxDeliveryStreamCounters}
       (
        {Counter.EndpointId}                 {PgSqlGuidType} NOT NULL,
        {Counter.LastAssignedSequenceNumber} bigint          NOT NULL,

        PRIMARY KEY ( {Counter.EndpointId} )
       )
       """,
      //One row, called a mark, for each tevent held for a required peer. It has no foreign key, because each deletion of a
      //dispatching row would then have to search this table for a mark.
      $"""
       CREATE TABLE IF NOT EXISTS {tables.OutboxHeldTevents}
       (
        {Held.EndpointId}    {PgSqlGuidType} NOT NULL,
        {Held.TessageId}     {PgSqlGuidType} NOT NULL,
        {Held.TypeClosureId} {PgSqlGuidType} NOT NULL,

        PRIMARY KEY ( {Held.EndpointId}, {Held.TessageId} )
       )
       """,
      //The types by which subscriptions could match each held tevent, as they were when it was published: one row for each type
      //in a type closure.
      $"""
       CREATE TABLE IF NOT EXISTS {tables.OutboxHeldTeventTypeClosures}
       (
        {Closure.TypeClosureId} {PgSqlGuidType} NOT NULL,
        {Closure.TypeId}        TEXT            NOT NULL
       )
       """
   ];
}
