using Microsoft.CodeAnalysis;

namespace Compze.Tests.Infrastructure.ConsumerProjects;

public static class DiagnosticBX
{
   extension(IEnumerable<Diagnostic> @this)
   {
      public IReadOnlyList<string> GetFormattedErrors() =>
         [..@this.Where(it => it.Severity == DiagnosticSeverity.Error).Select(it => it.ToString())];
   }
}
