using System.Data.Common;
using System.Globalization;
using Compze.Tessaging._private.SqlLayer;
using Compze.Threading.ResourceAccess;
using Compze.TypeIdentifiers;
using Tessage = Compze.Tessaging._internal.SqlLayer.ITessagingSqlLayer.InboxTessageDatabaseSchemaStrings;

namespace Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;

sealed partial class InboxTessageTypes(StoredTypes storedTypes)
{
   readonly StoredTypes _storedTypes = storedTypes;

   readonly IThreadShared<Dictionary<(int Stored, int? Wrapped), TessageType>> _known = IThreadShared.New(new Dictionary<(int Stored, int? Wrapped), TessageType>());

   internal TessageType GetTessageType(int storedId, int? wrappedId = null)
   {
      if(_known.Locked(it => it.GetValueOrDefault((storedId, wrappedId))) is {} known) return known;
      var resolved = Resolve(storedId, wrappedId);
      _known.Locked(it => it[(storedId, wrappedId)] = resolved);
      return resolved;
   }

   internal void Include(int storedId, TypeId storedType, int? wrappedId, TypeId? wrappedType) =>
      _known.Locked(it => it[(storedId, wrappedId)] = TessageType.Create(storedType, wrappedType));

   internal static void ConfigureInternedTypeIdQuery(DbCommand command, EndpointTableSet tables, bool includeUnhandledTypes)
   {
      //A recovered unhandled row may still hold an older interned ID for its type when it is marked failed.
      var statuses = includeUnhandledTypes ? $"{(int)InboxTessageStatus.Failed}, {(int)InboxTessageStatus.UnHandled}" : $"{(int)InboxTessageStatus.Failed}";
#pragma warning disable CA2100 //review: The endpoint's table name, which EndpointTableSet asserts is an identifier, and the integers of two statuses.
      command.CommandText = $"SELECT DISTINCT {Tessage.TypeId}, {Tessage.FailedWrappedTeventTypeId} FROM {tables.InboxTessages} WHERE {Tessage.Status} IN ({statuses})";
#pragma warning restore CA2100
   }

   internal static (int Stored, int? Wrapped) ReadInternedTypeIds(DbDataReader reader) => (reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetInt32(1));

   internal void IncludeExisting(IEnumerable<(int Stored, int? Wrapped)> ids)
   {
      var resolved = ids.Select(id => (Ids: id, Type: Resolve(id.Stored, id.Wrapped))).ToList();
      _known.Locked(it =>
      {
         foreach(var (id, type) in resolved) it[id] = type;
      });
   }

   internal string SqlCondition(Type? tessageType)
   {
      if(tessageType == null) return "";
      var known = _known.Locked(it => it.ToList());
      var matches = known.Where(it => tessageType.IsAssignableFrom(it.Value.ApplicationType)).Select(it => it.Key).ToList();
      var stored = matches.Where(it => it.Wrapped == null).Select(it => it.Stored).ToList();
      var wrapped = matches.Where(it => it.Wrapped != null).Select(it => it.Wrapped!.Value).ToList();
      if(stored.Count == 0 && wrapped.Count == 0) return "AND 1 = 0";

      var conditions = new List<string>(2);
      if(stored.Count > 0) conditions.Add($"({Tessage.FailedWrappedTeventTypeId} IS NULL AND {Tessage.TypeId} IN ({SqlList(stored)}))");
      if(wrapped.Count > 0) conditions.Add($"{Tessage.FailedWrappedTeventTypeId} IN ({SqlList(wrapped)})");
      var typeCondition = $"AND ({string.Join(" OR ", conditions)})";

      //Excludes the wrappers that are gone, rather than select those of the matches: a recovered row may hold an older interned ID
      //for its wrapper's type than the one its mark included.
      var gone = known.Where(it => it.Value.IsStoredTypeGone).Select(it => it.Key.Stored).ToList();
      return gone.Count == 0 ? typeCondition : $"{typeCondition} AND {Tessage.TypeId} NOT IN ({SqlList(gone)})";

      static string SqlList(IEnumerable<int> ids) => string.Join(", ", ids.Distinct().Select(it => it.ToString(CultureInfo.InvariantCulture)));
   }

   TessageType Resolve(int storedId, int? wrappedId)
   {
      if(!_storedTypes.TryResolve(storedId, out var storedType, out var goneStoredType)) return TessageType.CreateGone(goneStoredType);
      if(wrappedId is not {} id) return TessageType.Create(storedType, wrappedType: null);
      return _storedTypes.TryResolve(id, out var wrappedType, out var goneWrappedType)
                ? TessageType.Create(storedType, wrappedType)
                : TessageType.CreateWithGoneWrappedType(storedType, goneWrappedType);
   }
}
