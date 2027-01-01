using Compze.Must;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.FramedConnections;
using Compze.Tests.Infrastructure;
using Compze.xUnitBDD;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

public class When_a_clients_timeout_for_opening_a_connection_elapses_just_as_the_negotiation_ends : UniversalTestBase
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(15);

   readonly TaskCompletionSource _retired = new(TaskCreationOptions.RunContinuationsAsynchronously);
   readonly ClientConnection _connection;
   Task<TransportResponse?> _exchange = null!;

   static readonly EndpointAddress Address = new(new Uri("compze.tcp://127.0.0.1:1/"));

   public When_a_clients_timeout_for_opening_a_connection_elapses_just_as_the_negotiation_ends() =>
      _connection = new ClientConnection(new CloseAtNegotiationEndConnectionOpener(),
                                         Address,
                                         new ExchangeFraming.ClientIntroduction(Guid.NewGuid(), connectionNumber: 1),
                                         onRetired: _ => _retired.TrySetResult(),
                                         ConnectionLog.ForClient,
                                         openAndNegotiateTimeout: TimeSpan.Zero);

   protected override async Task InitializeAsyncInternal()
   {
      _exchange = _connection.ExchangeAsync(new TransportRequest(TransportRequestKind.EndpointDiscoveryQuery, TessageId.New(), "type", "type", body: ""), RequestDestination.ForAnyInstanceAt(Address), CancellationToken.None);
      _connection.Start();
      await _retired.Task.WaitAsync(TestTimeout);
   }

   protected override async Task DisposeAsyncInternal() => await _connection.DisposeAsync();

   [XF] public void a_connection_may_replace_it() => _connection.CanReconnect.Must().BeTrue();
   [XF] public void what_ended_it_is_the_timeout() => _connection.CreatePreSendFailure().CallerException.InnerException.Must().BeAssignableTo<TimeoutException>();
   [XF] public async Task the_request_that_waited_for_it_was_certainly_never_written() => (await _exchange.WaitAsync(TestTimeout)).Must().BeNull();
}
