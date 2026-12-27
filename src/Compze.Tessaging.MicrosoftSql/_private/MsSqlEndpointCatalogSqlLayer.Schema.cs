using Catalog = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.EndpointCatalogDatabaseSchemaStrings;

namespace Compze.Tessaging.MicrosoftSql._private;

partial class MsSqlEndpointCatalogSqlLayer
{
   //The table has no endpoint's prefix, because the endpoint catalog is the only Tessaging table that all endpoints of the domain
   //database share.
   public const string SchemaCreationSql =
      $"""

       IF NOT EXISTS (select name from sys.tables where name = '{Catalog.TableName}')
       BEGIN
           CREATE TABLE {Catalog.TableName}
           (
               {Catalog.EndpointName}          nvarchar(64)     NOT NULL,
               {Catalog.EndpointId}            uniqueidentifier NOT NULL,
               {Catalog.CreatedUtc}            datetime2        NOT NULL,

               CONSTRAINT PK_{Catalog.TableName} PRIMARY KEY CLUSTERED ( {Catalog.EndpointName} ),

               CONSTRAINT IX_{Catalog.TableName}_Unique_{Catalog.EndpointId} UNIQUE ( {Catalog.EndpointId} )
           )
       END

       """;
}
