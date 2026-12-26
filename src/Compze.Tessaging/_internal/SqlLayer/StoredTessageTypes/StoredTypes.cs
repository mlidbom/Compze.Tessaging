using System.Diagnostics.CodeAnalysis;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;

sealed class StoredTypes(StoredTypes.TryGetTypeId tryGetTypeId, Func<int, string?> findLastKnownName, Func<TypeId, int> getOrInternId, Func<string, int?> findInternedId)
{
   internal delegate bool TryGetTypeId(int internedId, [NotNullWhen(true)] out TypeId? type);

   readonly TryGetTypeId _tryGetTypeId = tryGetTypeId;
   readonly Func<int, string?> _findLastKnownName = findLastKnownName;
   readonly Func<TypeId, int> _getOrInternId = getOrInternId;
   readonly Func<string, int?> _findInternedId = findInternedId;

   internal bool TryResolve(int internedId, [NotNullWhen(true)] out TypeId? type, [NotNullWhen(false)] out RemovedType? removedType)
   {
      var isFound = _tryGetTypeId(internedId, out type);
      removedType = isFound ? null : new RemovedType(internedId, _findLastKnownName(internedId) ?? throw new InvalidOperationException($"The domain database stores a tessage of the type interned as {internedId}, and has no record of that type."));
      return isFound;
   }

   internal IReadOnlyList<RemovedType> FindRemovedTypes(IEnumerable<int> internedIds)
   {
      var removedTypes = new List<RemovedType>();
      foreach(var internedId in internedIds)
         if(!TryResolve(internedId, out _, out var removedType)) removedTypes.Add(removedType);
      return removedTypes;
   }

   internal void StoreName(TypeId type) => _getOrInternId(type);

   ///<summary>Does not check that the type has been removed. Returns null only if the database has no record of the type.</summary>
   internal RemovedType? FindRemovedType(string canonicalTypeId) =>
      _findInternedId(canonicalTypeId) is {} internedId && _findLastKnownName(internedId) is {} name ? new RemovedType(internedId, name) : null;
}
