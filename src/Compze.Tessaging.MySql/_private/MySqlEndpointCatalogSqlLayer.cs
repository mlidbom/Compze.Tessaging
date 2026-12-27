using Compze.Tessaging.Endpoints;
using Compze.Threading.Tasks;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Internals.Sql.Common.Commands;
using Compze.Internals.Sql.Common.ProcessLocks;
using Compze.Internals.Sql.MySql.Commands;
using Compze.Internals.Sql.MySql.Connections;
using Compze.Internals.Sql.MySql.Schema;
using Compze.Threading;
using MySqlConnector;
using Catalog = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.EndpointCatalogDatabaseSchemaStrings;

namespace Compze.Tessaging.MySql._private;

partial class MySqlEndpointCatalogSqlLayer(IMySqlConnectionPool connectionFactory, MySqlSqlLayerSchemaManager schemaManager, IDatabaseProcessLocks processLocks) : ITessagingSqlLayer.IEndpointCatalogSqlLayer
{
   readonly IMySqlConnectionPool _connectionFactory = connectionFactory;
   readonly MySqlSqlLayerSchemaManager _schemaManager = schemaManager;
   readonly IDatabaseProcessLocks _processLocks = processLocks;

   public Task<IReadOnlyList<ITessagingSqlLayer.EndpointCatalogEntry>> GetEntriesAsync() => ReadEntriesAsync(filterClause: "", addFilterParameter: _ => {});

   public async Task<ITessagingSqlLayer.EndpointCatalogEntry?> GetEntryByNameAsync(string endpointName) =>
      (await ReadEntriesAsync($"WHERE {Catalog.EndpointName} = @filter", command => command.AddMediumTextParameter("filter", endpointName)).caf()).SingleOrDefault();

   public async Task<ITessagingSqlLayer.EndpointCatalogEntry?> GetEntryByEndpointIdAsync(EndpointId endpointId) =>
      (await ReadEntriesAsync($"WHERE {Catalog.EndpointId} = @filter", command => command.AddParameter("filter", endpointId.Value)).caf()).SingleOrDefault();

   public async Task<bool> TryInsertEntryAsync(string endpointName, EndpointId endpointId, DateTime utcNow) =>
      await _connectionFactory.UseCommandAsync(
         async command => 1 == await command
                   .SetCommandText(
                       //If another registration of the same name has inserted its row at the same time, INSERT IGNORE affects no
                       //row and doesn't fail. It would also ignore a violation of the unique EndpointId. The process lock covers
                       //that case: it checks that the id is unused before it inserts the row.
                       $"""

                        INSERT IGNORE INTO {Catalog.TableName}
                                    ({Catalog.EndpointName},  {Catalog.EndpointId},  {Catalog.CreatedUtc})
                            VALUES (@{Catalog.EndpointName}, @{Catalog.EndpointId}, @{Catalog.CreatedUtc})

                        """)
                   .AddMediumTextParameter(Catalog.EndpointName, endpointName)
                   .AddParameter(Catalog.EndpointId, endpointId.Value)
                   .AddDateTime2Parameter(Catalog.CreatedUtc, utcNow)
                   .ExecuteNonQueryAsync().caf()).caf();

   public async Task<IAsyncDisposable?> TryTakeProcessLockAsync(string lockName, string purpose, Action<Exception> onLockLost) =>
      await _processLocks.TryTakeAsync(lockName, purpose, WaitTimeout.Zero, onLockLost).caf();

   public async Task<string?> FindProcessLockHolderAsync(string lockName) => await _processLocks.FindRecordedHolderAsync(lockName).caf();

   public async Task<string> GetDatabaseDescriptionAsync() => await _processLocks.GetDatabaseDescriptionAsync().caf();

   public async Task<ITessagingSqlLayer.ProcessLockHandoverResult> TryTakeProcessLockWithHandoverAsync(string lockName, string purpose, WaitTimeout timeout, Action<Exception> onLockLost, CancellationToken cancellationToken)
   {
      var lockResult = await _processLocks.TryTakeWithHandoverAsync(lockName, purpose, timeout, onLockLost, cancellationToken).caf();
      return new ITessagingSqlLayer.ProcessLockHandoverResult(lockResult.Hold, lockResult.RequestDuration);
   }

   public async Task<string?> FindProcessLockRequesterAsync(string lockName, CancellationToken cancellationToken) => await _processLocks.FindHandoverRequesterAsync(lockName, cancellationToken).caf();

   async Task<IReadOnlyList<ITessagingSqlLayer.EndpointCatalogEntry>> ReadEntriesAsync(string filterClause, Action<MySqlCommand> addFilterParameter) =>
      await _connectionFactory.ReadRowsAsync(
         command =>
         {
            command.SetCommandText(
               $"""

                SELECT {Catalog.EndpointName}, {Catalog.EndpointId}
                FROM {Catalog.TableName} {filterClause}

                """);
            addFilterParameter(command);
         },
         reader => new ITessagingSqlLayer.EndpointCatalogEntry(endpointName: reader.GetString(0), endpointId: new EndpointId(reader.GetGuid(1)))).caf();

   public Task InitAsync()
   {
      _schemaManager.EnsureSchemaInitialized();
      return Task.CompletedTask;
   }
}
