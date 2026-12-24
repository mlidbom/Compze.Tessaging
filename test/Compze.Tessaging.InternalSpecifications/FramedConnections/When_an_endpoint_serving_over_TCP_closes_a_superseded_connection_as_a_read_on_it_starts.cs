using Compze.Must;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.FramedConnections;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

///<summary>An endpoint closes a client instance's connection when the instance introduces a newer one, and over TCP that close<br/>
/// can come just as the endpoint begins its next read on the older connection: <see cref="CloseOnReadTcpConnection"/><br/>
/// makes it come then every time. The read fails because of the close, which ends the endpoint's serving of the older<br/>
/// connection and nothing else: the endpoint serves the newer one, and goes on running.</summary>
public class When_an_endpoint_serving_over_TCP_closes_a_superseded_connection_as_a_read_on_it_starts : UniversalTestBase
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(15);

   readonly Guid _clientInstance = Guid.NewGuid();
   HostedTcpEndpoint<CloseOnReadTcpConnection>? _endpoint;
   ClientConnection? _olderConnection;
   ClientConnection? _newerConnection;
   TransportResponse? _newerConnectionResponse;
   AggregateException? _hostDisposalException;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      _endpoint = await HostedTcpEndpoint<CloseOnReadTcpConnection>.StartAsync(connection => new CloseOnReadTcpConnection(connection));

      _olderConnection = _endpoint.Connect(_clientInstance, number: 1);
      var serverSideOlderConnection = await _endpoint.FirstConnection.WaitAsync(TestTimeout);
      await serverSideOlderConnection.ReadAwaitingClose.WaitAsync(TestTimeout);

      _newerConnection = _endpoint.Connect(_clientInstance, number: 2);
      _newerConnectionResponse = await _endpoint.QueryEndpointAsync(_newerConnection).WaitAsync(TestTimeout);

      await DisposeConnectionsAsync();
      _hostDisposalException = await _endpoint.DisposeHostAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      await DisposeConnectionsAsync();
      if(_endpoint != null) await _endpoint.DisposeAsync();
      await base.DisposeAsyncInternal();
   }

   [PCT] public void the_endpoint_responds_to_a_request_on_the_newer_connection() => _newerConnectionResponse!.Outcome.Must().Be(TransportOutcome.Success);
   [PCT] public void no_fatal_failure_stops_the_endpoint() => _endpoint!.FatalFailures.Reported.Select(failure => failure.ToString()).ToList().Must().BeEmpty();
   [PCT] public void disposing_the_host_reports_no_failure() => _hostDisposalException.Must().BeNull();

   async Task DisposeConnectionsAsync()
   {
      if(_newerConnection != null) await _newerConnection.DisposeAsync();
      if(_olderConnection != null) await _olderConnection.DisposeAsync();
   }
}
