namespace Compze.Tessaging._internal.SqlLayer;

sealed class DeletionSqlDialect(string falseLiteral, IReadOnlyList<string> sessionSettings)
{
   internal string FalseLiteral { get; } = falseLiteral;
   internal IReadOnlyList<string> SessionSettings { get; } = sessionSettings;
}
