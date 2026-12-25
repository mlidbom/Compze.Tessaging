using System.Net.Sockets;
using Compze.Must;
using Compze.Tessaging._private.Transport;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

public class When_the_operating_system_gives_up_a_connection_that_an_endpoint_serves_over_TCP : UniversalTestBase
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(15);

   static readonly IReadOnlyList<SocketError> Errors =
   [
      SocketError.ConnectionReset, SocketError.ConnectionAborted, SocketError.TimedOut, SocketError.NetworkReset, SocketError.Shutdown,
      SocketError.HostUnreachable, SocketError.NetworkUnreachable, SocketError.HostDown, SocketError.ConnectionRefused
   ];

   readonly List<SocketError> _errorsReportedAsFatal = [];
   readonly List<SocketError> _errorsFollowedByUnservedConnection = [];
   readonly List<SocketError> _hostDisposalErrors = [];

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      foreach(var error in Errors) await FailConnectionAndRecordOutcomeAsync(error);
   }

   async Task FailConnectionAndRecordOutcomeAsync(SocketError error)
   {
      await using var endpoint = await HostedTcpEndpoint<FailedReadTcpConnection>.StartAsync(connection => new FailedReadTcpConnection(connection, error));
      await using var failedConnection = endpoint.Connect(clientInstance: Guid.NewGuid(), number: 1);
      await (await endpoint.FirstConnection.WaitAsync(TestTimeout)).Closed.WaitAsync(TestTimeout);

      await using var anotherConnection = endpoint.Connect(clientInstance: Guid.NewGuid(), number: 1);
      if(!await IsServedAsync(endpoint.QueryEndpointAsync(anotherConnection))) _errorsFollowedByUnservedConnection.Add(error);
      if(await endpoint.DisposeHostAsync() != null) _hostDisposalErrors.Add(error);
      if(endpoint.FatalFailures.Reported.Count != 0) _errorsReportedAsFatal.Add(error);
   }

   static async Task<bool> IsServedAsync(Task<TransportResponse?> exchange)
   {
      try { return await exchange.WaitAsync(TestTimeout) is { Outcome: TransportOutcome.Success }; }
      catch(PeerExchangeFailedException) { return false; }
   }

   [PCT] public void no_fatal_failure_is_reported() => _errorsReportedAsFatal.Must().BeEmpty();
   [PCT] public void the_endpoint_serves_another_connection() => _errorsFollowedByUnservedConnection.Must().BeEmpty();
   [PCT] public void disposing_the_host_reports_no_failure() => _hostDisposalErrors.Must().BeEmpty();
}
