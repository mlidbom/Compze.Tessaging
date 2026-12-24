using System.Collections.Concurrent;
using Compze.Internals.Logging;
using Compze.Tessaging.Endpoints.Discovery;
using Xunit;

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

///<summary>Records what Compze logs in this process, at every level, and passes it on. A process has one log backend, which this replaces until it is disposed, so a<br/>
/// specification that uses it is in the collection <see cref="SpecificationsRecordingTheLog"/>.</summary>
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

   ///<summary>The lines above debug level whose message or exception names <paramref name="about"/>.</summary>
   internal IEnumerable<LogLine> GetLinesAboveDebugLevel(EndpointAddress about) =>
      _lines.Where(it => it.Level is not (LogLevel.Debug or LogLevel.Trace) && $"{it.RenderedMessage()} {it.Exception}".Contains(about.Uri.ToString(), StringComparison.Ordinal));

   public void Dispose()
   {
      CompzeLogger.Backend = _backend;
      CompzeLogger.LogLevel = _level;
   }
}

///<summary>The collection of the specifications that use a <see cref="RecordedLog"/>, which therefore don't run at the same time as each other.</summary>
[CollectionDefinition(nameof(SpecificationsRecordingTheLog))]
#pragma warning disable CA1711 // Identifiers should not have incorrect suffix
public class SpecificationsRecordingTheLog;
#pragma warning restore CA1711 // Identifiers should not have incorrect suffix
