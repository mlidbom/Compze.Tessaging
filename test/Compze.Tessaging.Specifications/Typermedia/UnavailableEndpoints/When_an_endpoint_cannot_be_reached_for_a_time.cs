using System.Collections.Concurrent;
using Compze.Internals.Logging;
using Compze.Must;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.BestEffort;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

///<summary>The Caller's connection to the Server is lost, and the Server can't be reached until later. The Caller's call waits meanwhile, and then succeeds.</summary>
public class When_an_endpoint_cannot_be_reached_for_a_time : ReplacedServerSpecification
{
   DeliveryRelay _relay = null!;

   protected override async Task<EndpointAddress> GetDiscoveredAddressAsync(BestEffortEndpoint server)
   {
      _relay = await StartRelayAsync(server);
      return _relay.Address;
   }

   ///<summary>A program with a client can be a command, whose user is told nothing of a connection that was lost and made again.</summary>
   [PCTForEachCaller] public async Task an_endpoint_logs_it_and_a_client_logs_nothing_of_it_above_debug_level()
   {
      using var log = new RecordedLog();
      _relay.Block().EndConnections();
      var call = await StartWaitingCallAsync(navigator => navigator.GetAsync(new NumberTuery()));
      var questionsBefore = _relay.ConnectionsWhileBlocked;
      await ReconcileUntilAsync(() => _relay.ConnectionsWhileBlocked > questionsBefore + 1); //Discovery has failed to connect too.
      _relay.Unblock();
      await ReconcileUntilCompletedAsync(call);

      log.GetLinesAboveDebugLevel(about: _relay.Address).Any().Must().Be(Caller is CallingEndpoint);
   }

   ///<summary>Records what Compze logs in this process, at every level, and passes it on.</summary>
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

      internal IEnumerable<LogLine> GetLinesAboveDebugLevel(EndpointAddress about) =>
         _lines.Where(it => it.Level is not (LogLevel.Debug or LogLevel.Trace) && it.RenderedMessage().Contains(about.Uri.ToString(), StringComparison.Ordinal));

      public void Dispose()
      {
         CompzeLogger.Backend = _backend;
         CompzeLogger.LogLevel = _level;
      }
   }
}
