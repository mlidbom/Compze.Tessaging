using Compze.Must;
using Compze.Tessaging._private.Transport.FramedConnections;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Clock;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

public abstract class When_an_endpoint_serving_over_TCP_stops : UniversalTestBase
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(15);

   readonly AbortedOperationTcpConnection.Operation _abortedOperation;
   HostedTcpEndpoint<AbortedOperationTcpConnection>? _endpoint;
   ClientConnection? _client;
   AggregateException? _hostDisposalException;

   private protected When_an_endpoint_serving_over_TCP_stops(AbortedOperationTcpConnection.Operation abortedOperation) => _abortedOperation = abortedOperation;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      _endpoint = await HostedTcpEndpoint<AbortedOperationTcpConnection>.StartAsync(connection => new AbortedOperationTcpConnection(connection, _abortedOperation));
      _client = _endpoint.Connect(clientInstance: Guid.NewGuid(), number: 1);
      var serverSideConnection = await _endpoint.FirstConnection.WaitAsync(TestTimeout);
      await serverSideConnection.OperationAwaitingCancellation.WaitAsync(TestTimeout);

      var disposalTask = _endpoint.DisposeHostAsync();
      await _endpoint.Clock.AdvanceUntilCompletedAsync(disposalTask, step: TimeSpan.FromSeconds(5)); //The step is the time that the clients have to close their connections.
      _hostDisposalException = await disposalTask;
   }

   protected override async Task DisposeAsyncInternal()
   {
      if(_client != null) await _client.DisposeAsync();
      if(_endpoint != null) await _endpoint.DisposeAsync();
      await base.DisposeAsyncInternal();
   }

   IReadOnlyList<string> ReportedFatalFailures => [.._endpoint!.FatalFailures.Reported.Select(failure => failure.ToString())];

   public class as_a_read_of_a_connection_starts() : When_an_endpoint_serving_over_TCP_stops(AbortedOperationTcpConnection.Operation.Read)
   {
      [PCT] public void no_fatal_failure_is_reported() => ReportedFatalFailures.Must().BeEmpty();
      [PCT] public void disposing_the_host_reports_no_failure() => _hostDisposalException.Must().BeNull();
   }

   public class as_the_write_that_accepts_a_connection_starts() : When_an_endpoint_serving_over_TCP_stops(AbortedOperationTcpConnection.Operation.Write)
   {
      [PCT] public void no_fatal_failure_is_reported() => ReportedFatalFailures.Must().BeEmpty();
      [PCT] public void disposing_the_host_reports_no_failure() => _hostDisposalException.Must().BeNull();
   }
}
