using Catalog = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.EndpointCatalogDatabaseSchemaStrings;

namespace Compze.Tessaging.PostgreSql._private;

partial class PgSqlEndpointCatalogSqlLayer
{
   const string PgSqlGuidType = "UUID";

   //The table has no endpoint's prefix, because the endpoint catalog is the only Tessaging table that all endpoints of the domain
   //database share.
   public static readonly IReadOnlyList<string> SchemaCreationStatements =
   [
      $"""
       CREATE TABLE IF NOT EXISTS {Catalog.TableName}
       (
         {Catalog.EndpointName}          TEXT            NOT NULL,
         {Catalog.EndpointId}            {PgSqlGuidType} NOT NULL,
         {Catalog.CreatedUtc}            timestamptz     NOT NULL,

         PRIMARY KEY ( {Catalog.EndpointName} ),

         CONSTRAINT IX_{Catalog.TableName}_Unique_{Catalog.EndpointId} UNIQUE ( {Catalog.EndpointId} )
       )
       """
   ];
}
