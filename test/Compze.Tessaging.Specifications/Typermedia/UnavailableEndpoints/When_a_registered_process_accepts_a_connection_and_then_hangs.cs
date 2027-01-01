using Compze.Internals.Logging;
using Compze.Internals.Logging.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Specifications.FramedConnections;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Typermedia.UnavailableEndpoints;

public class When_a_registered_process_accepts_a_connection_and_then_hangs : CallerSpecification
{
   readonly TestServerPeer _hangingProcess = TestServerPeer.CreateForCurrentTransport();

   [PCTForEachCaller] public async Task an_endpoint_logs_that_it_gave_up_the_connection_and_a_client_logs_nothing_of_it_above_debug_level()
   {
      using var log = ILogRecorder.Start(LogLevel.Info);
      Disposables.Add(_hangingProcess);
      Discovery.Registry.AnnounceEndpointAddress(EndpointId.New(), _hangingProcess.Address);
      using var timeout = new CancellationTokenSource(WaitTimeout);
      await ReconcileUntilCompletedAsync(_hangingProcess.AcceptConnectionAndReadIntroductionAsync(timeout.Token));
      await _hangingProcess.AwaitConnectionClosedByClientAsync(timeout.Token);
      await _hangingProcess.AcceptConnectionAndReadIntroductionAsync(timeout.Token); //When the Caller opens this second connection, it has already logged everything that it logs about the first one.

      log.Lines.Must(it => it.Any(line => HasAddress(line, _hangingProcess.Address)) == (Caller is CallingEndpoint));
   }
}
