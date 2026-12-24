using System.Net.Sockets;
using Compze.Must;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.Transport.Tcp;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

///<summary>A read fails on a connection that an endpoint serves over TCP, because the operating system has no buffer space left. Neither the<br/>
/// endpoint, the client nor the network ended the connection. That is a failure of the endpoint's own, and the endpoint stops on it.</summary>
public class When_a_read_fails_for_lack_of_buffer_space_on_a_connection_that_an_endpoint_serves_over_TCP : UniversalTestBase
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(15);

   HostedTcpEndpoint<FailedReadTcpConnection>? _endpoint;
   Stream? _client;
   AggregateException? _hostDisposalException;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      _endpoint = await HostedTcpEndpoint<FailedReadTcpConnection>.StartAsync(connection => new FailedReadTcpConnection(connection, SocketError.NoBufferSpaceAvailable));
      _client = new TcpConnectionOpener().OpenConnection(_endpoint.Address, CancellationToken.None);
      await _endpoint.FatalFailures.FirstReported.WaitAsync(TestTimeout);
      _hostDisposalException = await _endpoint.DisposeHostAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      if(_client != null) await _client.DisposeAsync();
      if(_endpoint != null) await _endpoint.DisposeAsync();
      await base.DisposeAsyncInternal();
   }

   [PCT] public void the_failure_is_the_endpoints_fatal_failure() => FindSocketError(_endpoint!.FatalFailures.Reported.Single()).Must().Be(SocketError.NoBufferSpaceAvailable);
   [PCT] public void disposing_the_host_reports_the_failure() => FindSocketError(_hostDisposalException!.Flatten().InnerExceptions.OfType<TaskRunnerException>().First()).Must().Be(SocketError.NoBufferSpaceAvailable);

   static SocketError FindSocketError(Exception failure) => ((SocketException)failure.GetBaseException()).SocketErrorCode;
}
