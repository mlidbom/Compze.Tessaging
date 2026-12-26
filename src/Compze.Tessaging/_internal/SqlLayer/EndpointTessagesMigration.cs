using Compze.Internals.Serialization;
using Compze.SerializedData;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.TessageBus._private;
using Compze.Tessaging.TessageBus._private.Inbox;
using Compze.Tessaging._private.EndpointCatalog;
using Compze.Tessaging._private.SqlLayer;
using Compze.Tessaging._private.Transport;
using Compze.Threading.Tasks;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._internal.SqlLayer;

sealed class EndpointTessagesMigration
{
   internal const string StoreName = "the inboxes and outboxes of the domain database's endpoints";

   const string Purpose = "migrating the serialized data of the domain database";

   readonly ITessagingSqlLayer.IEndpointCatalogSqlLayer _catalog;
   readonly EndpointTableNumbering _numbering;
   readonly ITypeMap _typeMap;
   readonly Func<int, TypeId?> _resolveTypeId;
   readonly TessagingSerializer _serializer;

   internal EndpointTessagesMigration(ITessagingSqlLayer.IEndpointCatalogSqlLayer catalog, EndpointTableNumbering numbering, ITypeMap typeMap, Func<int, TypeId?> resolveTypeId)
   {
      _catalog = catalog;
      _numbering = numbering;
      _typeMap = typeMap;
      _resolveTypeId = resolveTypeId;
      _serializer = new TessagingSerializer(typeMap);
   }

   internal async Task<IReadOnlyList<CatalogEndpoint>> GetEndpointsAsync() =>
      [..(await _catalog.GetEntriesAsync().caf()).Select(it => new CatalogEndpoint(it.EndpointName, _numbering.GetTableSet(it.EndpointName, it.EndpointId)))];

   internal async Task<IAsyncDisposable> TakeExclusiveUseAsync()
   {
      var holds = new ProcessLockHolds();
      try
      {
         foreach(var endpoint in await GetEndpointsAsync().caf())
         {
            var lockName = EndpointProcessLock.GetLockName(endpoint.Name);
            holds.Add(await _catalog.TryTakeProcessLockAsync(lockName, Purpose, onLockLost: _ => {}).caf()
                   ?? throw new InvalidOperationException(
                         $"The endpoint {endpoint.Name} is running, so the serialized data of the domain database {await _catalog.GetDatabaseDescriptionAsync().caf()} was not migrated. "
                       + $"The endpoint's process lock is held {await _catalog.FindProcessLockHolderAsync(lockName).caf() ?? "by a process that is not recorded as its holder"}. "
                       + "Stop every process that uses the database, and run the migration again."));
         }

         return holds;
      }
      catch
      {
         await holds.DisposeAsync().caf();
         throw;
      }
   }

   internal void AssertStoredTessageTypesMapped(IReadOnlyList<TableTessageTypes> tables)
   {
      var unmapped = tables.SelectMany(table => table.Types.Where(it => _resolveTypeId(it.InternedId) is null).Select(type => (table, type))).ToList();
      if(unmapped.Count > 0)
         throw new InvalidOperationException(
            $"The serialized data of the domain database was not migrated, because the database contains tessages of types that the type map does not map:{Environment.NewLine}"
          + string.Join(Environment.NewLine, unmapped.Select(it => $"The {it.table.Description}: {it.type.LastKnownName ?? $"the type interned as {it.type.InternedId}"}"
                                                                 + (it.type.AllDelivered ? ". All tessages of this type there have been delivered, so you can delete them instead of mapping the type." : ".")))
          + $"{Environment.NewLine}Map the types in the container that runs the migration, in the same way as in the application's containers.");
   }

   internal TessageRewriter CreateRewriter(SerializedDataVersions from, VerifyRewrittenValue verifyRewrittenValue) => new(this, from, verifyRewrittenValue);

   internal delegate void VerifyRewrittenValue(string description, Type declaredType, string stored, string rewritten, IStoredJson asRead);

   internal sealed class CatalogEndpoint
   {
      internal CatalogEndpoint(string name, EndpointTableSet tables)
      {
         Name = name;
         Tables = tables;
      }

      internal string Name { get; }
      internal EndpointTableSet Tables { get; }
   }

   internal sealed class TableTessageTypes
   {
      internal TableTessageTypes(CatalogEndpoint endpoint, string table, IReadOnlyCollection<StoredTessageType> types)
      {
         Description = $"{table} of the endpoint {endpoint.Name}";
         Types = types;
      }

      internal string Description { get; }

      internal IReadOnlyCollection<StoredTessageType> Types { get; }
   }

   internal sealed class StoredTessageType
   {
      internal StoredTessageType(int internedId, string? lastKnownName, bool allDelivered)
      {
         InternedId = internedId;
         LastKnownName = lastKnownName;
         AllDelivered = allDelivered;
      }

      internal int InternedId { get; }
      internal string? LastKnownName { get; }
      internal bool AllDelivered { get; }
   }

   internal sealed class TessageRewriter
   {
      readonly EndpointTessagesMigration _migration;
      readonly TessagingSerializer _sourceSerializer;
      readonly IStoredJson _sourceStoredJson;
      readonly IStoredJson _sourceStoredJsonSkippingUnknownMembers;
      readonly VerifyRewrittenValue _verify;

      internal TessageRewriter(EndpointTessagesMigration migration, SerializedDataVersions from, VerifyRewrittenValue verify)
      {
         _migration = migration;
         _sourceSerializer = TessagingSerializer.At(from, migration._typeMap);
         _sourceStoredJson = IStoredJson.At(from, migration._typeMap);
         _sourceStoredJsonSkippingUnknownMembers = IStoredJson.SkippingUnknownMembersAt(from, migration._typeMap);
         _verify = verify;
      }

      internal string RewriteInInbox(CatalogEndpoint endpoint, Guid tessageId, int internedTypeId, string body)
      {
         var type = GetTessageType(internedTypeId);
         var description = $"the tessage {tessageId} in the inbox of the endpoint {endpoint.Name}";
         if(type.TransportTessageType() is TransportTessageType.ExactlyOnceTevent or TransportTessageType.BestEffortTevent)
            return RewriteAndVerify(description, type, body, _sourceSerializer.DeserializeReceivedTevent(type, body), _sourceStoredJsonSkippingUnknownMembers);

         var tessage = _sourceSerializer.DeserializeTessage(type, body);
         var rewritten = RewriteAndVerify(description, type, body, tessage, _sourceStoredJson);
         return tessage is ScheduledTeventPublication publication ? RewriteScheduledTevent(description, publication) : rewritten;
      }

      internal string RewriteInOutbox(CatalogEndpoint endpoint, Guid tessageId, int internedTypeId, string body)
      {
         var type = GetTessageType(internedTypeId);
         return RewriteAndVerify($"the tessage {tessageId} in the outbox of the endpoint {endpoint.Name}", type, body, _sourceSerializer.DeserializeTessage(type, body), _sourceStoredJson);
      }

      string RewriteAndVerify(string description, Type type, string stored, ITessage tessage, IStoredJson asRead)
      {
         var rewritten = _migration._serializer.SerializeTessage(tessage);
         _verify(description, type, stored, rewritten, asRead);
         return rewritten;
      }

      string RewriteScheduledTevent(string description, ScheduledTeventPublication publication)
      {
         var teventType = _migration._typeMap.GetId(publication.TeventTypeId).Type;
         var tevent = _sourceSerializer.DeserializeTessage(teventType, publication.SerializedTevent);
         publication.SetSerializedTevent(RewriteAndVerify($"the tevent that {description} publishes", teventType, publication.SerializedTevent, tevent, _sourceStoredJson));
         return _migration._serializer.SerializeTessage(publication);
      }

      Type GetTessageType(int internedTypeId) =>
         (_migration._resolveTypeId(internedTypeId) ?? throw new InvalidOperationException($"The type interned as {internedTypeId} is not mapped. The migration should have detected this before it rewrote any tessage.")).Type;
   }

   sealed class ProcessLockHolds : IAsyncDisposable
   {
      readonly Stack<IAsyncDisposable> _holds = new();

      internal void Add(IAsyncDisposable hold) => _holds.Push(hold);

      public async ValueTask DisposeAsync()
      {
         while(_holds.TryPop(out var hold)) await hold.DisposeAsync().caf();
      }
   }
}
