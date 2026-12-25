using System.Diagnostics;
using System.Globalization;

namespace Compze.Tests.AcrossMachines.Lab;

static class LabReport
{
   internal static void WriteLine(string message) => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {message}");

   internal static string FormatElapsedMilliseconds(Stopwatch stopwatch) => stopwatch.Elapsed.TotalMilliseconds.ToString("F1", CultureInfo.InvariantCulture);
}
