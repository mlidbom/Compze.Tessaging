namespace Compze.Tessaging.TessageBus._private.RemovedTypes;

partial class PendingTessageTypesRemovedException
{
   internal sealed class Section(string heading, IEnumerable<string> lines, IReadOnlyList<string> deletionStatements)
   {
      readonly string _heading = heading;
      readonly IReadOnlyList<string> _lines = [..lines.Order(StringComparer.Ordinal)];

      internal bool IsEmpty => _lines.Count == 0;
      internal string Text => string.Join(Environment.NewLine, _lines.Select(it => $"- {it}").Prepend($"{_heading}:"));
      internal IReadOnlyList<string> DeletionStatements { get; } = deletionStatements;
   }
}
