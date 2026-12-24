using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Specifications.FramedConnections;
using Xunit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

///<summary>The Caller's registry lists a process that accepts the Caller's connection, and never negotiates. The Caller gives up the connection after 10 seconds of real time,<br/>
/// and opens another in its place.</summary>
[Collection(nameof(SpecificationsRecordingTheLog))]
public class When_a_registered_process_accepts_a_connection_and_then_hangs : CallerSpecification
{
   readonly TestServerPeer _hangingProcess = TestServerPeer.CreateForCurrentTransport();

   ///<summary>A program with a client can be a command, whose user is told nothing of a connection that couldn't be opened.</summary>
   [PCTForEachCaller] public async Task an_endpoint_logs_that_it_gave_up_the_connection_and_a_client_logs_nothing_of_it_above_debug_level()
   {
      using var log = new RecordedLog();
      Disposables.Add(_hangingProcess);
      Discovery.Registry.AnnounceEndpointAddress(EndpointId.New(), _hangingProcess.Address);
      using var timeout = new CancellationTokenSource(WaitTimeout);
      await ReconcileUntilCompletedAsync(_hangingProcess.AcceptConnectionAndReadIntroductionAsync(timeout.Token));
      await _hangingProcess.AwaitConnectionClosedByClientAsync(timeout.Token);
      await _hangingProcess.AcceptConnectionAndReadIntroductionAsync(timeout.Token); //The Caller has logged what it logs of the first before it opens this one.

      log.GetLinesAboveDebugLevel(about: _hangingProcess.Address).Any().Must().Be(Caller is CallingEndpoint);
   }
}
