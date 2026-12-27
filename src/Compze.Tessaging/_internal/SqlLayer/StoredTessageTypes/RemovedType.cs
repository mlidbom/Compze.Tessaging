using System.Globalization;
using System.Reflection.Metadata;
using Compze.Tessaging._private.SystemBX.ReflectionBX;

namespace Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;

sealed class RemovedType(int internedId, string lastKnownName)
{
   internal static string FormatInternedIdsAsSqlList(IEnumerable<RemovedType> types) => string.Join(", ", types.Select(it => it.InternedId.ToString(CultureInfo.InvariantCulture)));

   readonly string _lastKnownName = lastKnownName;

   internal int InternedId { get; } = internedId;

   internal string Name => TypeName.Parse(_lastKnownName, new TypeNameParseOptions { MaxNodes = int.MaxValue }).GetFullNameCompilable();
}
