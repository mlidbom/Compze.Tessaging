using System.Collections.Concurrent;
using Compze.Internals.Logging;
using Compze.Tessaging.Endpoints.Discovery;
using Xunit;

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

sealed class RecordedLog : ILogBackend, IDisposable
{
   readonly ILogBackend _backend = CompzeLogger.Backend;
   readonly LogLevel _level = CompzeLogger.LogLevel;
   readonly ConcurrentQueue<LogLine> _lines = new();

   internal RecordedLog()
   {
      CompzeLogger.LogLevel = LogLevel.Debug;
      CompzeLogger.Backend = this;
   }

   public void Write(LogLine line)
   {
      _lines.Enqueue(line);
      _backend.Write(line);
   }

   internal IEnumerable<LogLine> GetLinesAboveDebugLevel(EndpointAddress address) => GetLinesAboveDebugLevel(address.Uri.ToString());

   internal IEnumerable<LogLine> GetLinesAboveDebugLevel(string text) => GetLines(text).Where(it => it.Level is not (LogLevel.Debug or LogLevel.Trace));

   internal IEnumerable<LogLine> GetLines(string text) => _lines.Where(it => $"{it.RenderedMessage()} {it.Exception}".Contains(text, StringComparison.Ordinal));

   public void Dispose()
   {
      CompzeLogger.Backend = _backend;
      CompzeLogger.LogLevel = _level;
   }
}

[CollectionDefinition(nameof(LogRecordingSpecifications))]
#pragma warning disable CA1711 // Identifiers should not have incorrect suffix
public class LogRecordingSpecifications;
#pragma warning restore CA1711 // Identifiers should not have incorrect suffix
