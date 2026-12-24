using System.Net.Sockets;
using Compze.Must;
using Compze.Tessaging._private.Transport;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

///<summary>The operating system ends a connection that an endpoint serves over TCP: the client is gone, its machine vanished, or the<br/>
/// network to it broke. A read then fails with one of several errors, as the reason and the system would have it. Each ends that<br/>
/// connection and nothing else: the endpoint goes on serving others.</summary>
///<remarks>Each error is tried on an endpoint of its own, and each fact names the errors for which it doesn't hold.</remarks>
public class When_the_operating_system_gives_up_a_connection_that_an_endpoint_serves_over_TCP : UniversalTestBase
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(15);

   static readonly IReadOnlyList<SocketError> Errors =
   [
      SocketError.ConnectionReset, SocketError.ConnectionAborted, SocketError.TimedOut, SocketError.NetworkReset, SocketError.Shutdown,
      SocketError.HostUnreachable, SocketError.NetworkUnreachable, SocketError.HostDown, SocketError.ConnectionRefused
   ];

   readonly List<SocketError> _errorsReportedAsFatal = [];
   readonly List<SocketError> _errorsAfterWhichAnotherConnectionWasNotServed = [];
   readonly List<SocketError> _errorsTheHostsDisposalReported = [];

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      foreach(var error in Errors) await GiveUpConnectionAsync(error);
   }

   async Task GiveUpConnectionAsync(SocketError error)
   {
      await using var endpoint = await HostedTcpEndpoint<FailedReadTcpConnection>.StartAsync(connection => new FailedReadTcpConnection(connection, error));
      await using var connectionGivenUp = endpoint.Connect(clientInstance: Guid.NewGuid(), number: 1);
      await (await endpoint.FirstConnection.WaitAsync(TestTimeout)).Closed.WaitAsync(TestTimeout);

      await using var anotherConnection = endpoint.Connect(clientInstance: Guid.NewGuid(), number: 1);
      if(!await IsServedAsync(endpoint.QueryEndpointAsync(anotherConnection))) _errorsAfterWhichAnotherConnectionWasNotServed.Add(error);
      if(await endpoint.DisposeHostAsync() != null) _errorsTheHostsDisposalReported.Add(error);
      if(endpoint.FatalFailures.Reported.Count != 0) _errorsReportedAsFatal.Add(error);
   }

   ///<summary>Whether <paramref name="exchange"/> got its response. An endpoint that stops ends it with a failure, or never takes its connection.</summary>
   static async Task<bool> IsServedAsync(Task<TransportResponse?> exchange)
   {
      try { return await exchange.WaitAsync(TestTimeout) is { Outcome: TransportOutcome.Success }; }
      catch(PeerExchangeFailedException) { return false; }
   }

   [PCT] public void no_fatal_failure_is_reported() => _errorsReportedAsFatal.Must().BeEmpty();
   [PCT] public void the_endpoint_serves_another_connection() => _errorsAfterWhichAnotherConnectionWasNotServed.Must().BeEmpty();
   [PCT] public void disposing_the_host_reports_no_failure() => _errorsTheHostsDisposalReported.Must().BeEmpty();
}
