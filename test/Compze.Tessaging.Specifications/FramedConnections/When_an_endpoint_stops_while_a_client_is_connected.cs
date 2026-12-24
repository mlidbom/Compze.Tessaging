using Compze.Must;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.FramedConnections;

///<summary>As its stop begins, an endpoint tells each connected client so, and goes on reading and replying until the client has closed its<br/>
/// connection. So nothing that the client sends goes unread, however late in the stop it is sent.</summary>
///<remarks>The client is played by hand, so it closes its connection only when the specification does. Its first call has begun to run when the<br/>
/// stop begins.</remarks>
public class When_an_endpoint_stops_while_a_client_is_connected : GreeterEndpointSpecification
{
   static readonly TimeSpan ClientCloseTimeout = TimeSpan.FromSeconds(5);

   readonly List<TestClientConnection> _connections = [];
   TestClientConnection _connection = null!;
   Task _stopping = null!;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      _connection = await OpenConnectionAsync();
      await _connection.IntroduceAndAwaitAcceptanceAsync(clientInstance: Guid.NewGuid(), connectionNumber: 1, TimeoutToken);
      await SendTueryAsync(_connection, exchangeId: 1, HeldName);
      await HeldGreetingBegun;
      _stopping = Endpoint.StopAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      foreach(var connection in _connections) await connection.DisposeAsync();
      await base.DisposeAsyncInternal();
   }

   async Task<TestClientConnection> OpenConnectionAsync()
   {
      var connection = await TestClientConnection.OpenAsync(EndpointAddress, TimeoutToken);
      _connections.Add(connection);
      return connection;
   }

   [PCT] public async Task the_endpoint_tells_the_client_so_while_the_call_that_runs_goes_on()
   {
      await _connection.ReadStopNoticeAsync(TimeoutToken);
      _stopping.IsCompleted.Must().BeFalse();
   }

   [PCT] public async Task the_endpoint_rejects_a_call_sent_after_that_and_then_replies_to_the_one_that_ran()
   {
      await _connection.ReadStopNoticeAsync(TimeoutToken);
      await SendTueryAsync(_connection, exchangeId: 2, "too late");
      (await _connection.ReadOutcomeAsync(TimeoutToken)).Must().Be((2UL, FramedConnectionWire.StoppingBeforeExecution));
      ReleaseHeldGreeting();
      (await _connection.ReadOutcomeAsync(TimeoutToken)).Must().Be((1UL, FramedConnectionWire.Success));
   }

   [PCT] public async Task the_endpoint_tells_a_client_that_connects_later_so_as_soon_as_it_has_accepted_the_connection()
   {
      var later = await OpenConnectionAsync();
      await later.IntroduceAndAwaitAcceptanceAsync(clientInstance: Guid.NewGuid(), connectionNumber: 1, TimeoutToken);
      await later.ReadStopNoticeAsync(TimeoutToken);
   }

   ///<summary>The endpoint has executed everything, and waits only for its clients to close their connections.</summary>
   public class and_the_endpoint_has_finished_all_it_executed : When_an_endpoint_stops_while_a_client_is_connected
   {
      TestClientConnection _silentConnection = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _silentConnection = await OpenConnectionAsync();
         var waitingForClients = Clock.AwaitTimerCreationAsync(ClientCloseTimeout);
         await _connection.ReadStopNoticeAsync(TimeoutToken);
         ReleaseHeldGreeting();
         (await _connection.ReadOutcomeAsync(TimeoutToken)).Must().Be((1UL, FramedConnectionWire.Success));
         await waitingForClients.WaitAsync(TimeoutToken);
         _stopping.IsCompleted.Must().BeFalse();
      }

      [PCT] public async Task the_endpoint_still_rejects_a_call()
      {
         await SendTueryAsync(_connection, exchangeId: 2, "at the last moment");
         (await _connection.ReadOutcomeAsync(TimeoutToken)).Must().Be((2UL, FramedConnectionWire.StoppingBeforeExecution));
      }

      [PCT] public async Task the_stop_ends_once_the_client_has_closed_its_connection()
      {
         await _connection.DisposeAsync();
         await _stopping.WaitAsync(TimeoutToken);
      }

      [PCT] public async Task a_connection_on_which_the_client_has_said_nothing_is_closed_at_once() =>
         (await _silentConnection.CountBytesUntilDisconnectAsync(TimeoutToken)).Must().Be(0);

      [PCT] public async Task the_endpoint_closes_a_connection_that_the_client_has_not_closed_five_seconds_later()
      {
         Clock.Advance(ClientCloseTimeout);
         await _stopping.WaitAsync(TimeoutToken);
         (await _connection.CountBytesUntilDisconnectAsync(TimeoutToken)).Must().Be(0);
      }
   }
}
