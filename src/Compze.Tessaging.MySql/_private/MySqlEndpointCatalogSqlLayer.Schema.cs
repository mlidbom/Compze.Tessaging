using Catalog = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.EndpointCatalogDatabaseSchemaStrings;

namespace Compze.Tessaging.MySql._private;

partial class MySqlEndpointCatalogSqlLayer
{
   const string MySqlGuidType = "CHAR(36)";

   //The table has no endpoint's prefix, because the endpoint catalog is the only Tessaging table that all endpoints of the domain
   //database share.
   public const string SchemaCreationSql =
      $"""

        CREATE TABLE IF NOT EXISTS {Catalog.TableName}
        (
            {Catalog.EndpointName}          VARCHAR(64)     NOT NULL,
            {Catalog.EndpointId}            {MySqlGuidType} NOT NULL,
            {Catalog.CreatedUtc}            datetime(6)     NOT NULL,

            PRIMARY KEY ( {Catalog.EndpointName} ),

            UNIQUE INDEX IX_{Catalog.TableName}_Unique_{Catalog.EndpointId} ( {Catalog.EndpointId} )
        )
        ENGINE = InnoDB
        DEFAULT CHARACTER SET = utf8mb4;

       """;
}
