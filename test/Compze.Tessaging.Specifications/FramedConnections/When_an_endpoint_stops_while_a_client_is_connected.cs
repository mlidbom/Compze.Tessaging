using Compze.Must;
using Compze.Tests.Infrastructure.XUnit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.FramedConnections;

public class When_an_endpoint_stops_while_a_client_is_connected : GreeterEndpointSpecification
{
   static readonly TimeSpan ClientCloseTimeout = TimeSpan.FromSeconds(5);

   readonly List<TestClientConnection> _connections = [];
   TestClientConnection _connection = null!;
   Task _stopTask = null!;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      _connection = await OpenConnectionAsync();
      await _connection.IntroduceAndAwaitAcceptanceAsync(clientInstance: Guid.NewGuid(), connectionNumber: 1, TimeoutToken);
      await SendTueryAsync(_connection, exchangeId: 1, HeldName);
      await HeldGreetingStarted;
      _stopTask = Endpoint.StopAsync();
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
      _stopTask.IsCompleted.Must().BeFalse();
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

   public class and_the_endpoint_has_finished_all_it_executed : When_an_endpoint_stops_while_a_client_is_connected
   {
      TestClientConnection _silentConnection = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _silentConnection = await OpenConnectionAsync();
         var clientCloseTimerCreation = Clock.AwaitTimerCreationAsync(ClientCloseTimeout);
         await _connection.ReadStopNoticeAsync(TimeoutToken);
         ReleaseHeldGreeting();
         (await _connection.ReadOutcomeAsync(TimeoutToken)).Must().Be((1UL, FramedConnectionWire.Success));
         await clientCloseTimerCreation.WaitAsync(TimeoutToken);
         _stopTask.IsCompleted.Must().BeFalse();
      }

      [PCT] public async Task the_endpoint_still_rejects_a_call()
      {
         await SendTueryAsync(_connection, exchangeId: 2, "at the last moment");
         (await _connection.ReadOutcomeAsync(TimeoutToken)).Must().Be((2UL, FramedConnectionWire.StoppingBeforeExecution));
      }

      [PCT] public async Task the_stop_ends_once_the_client_has_closed_its_connection()
      {
         await _connection.DisposeAsync();
         await _stopTask.WaitAsync(TimeoutToken);
      }

      [PCT] public async Task a_connection_on_which_the_client_has_said_nothing_is_closed_at_once() =>
         (await _silentConnection.CountBytesUntilDisconnectAsync(TimeoutToken)).Must().Be(0);

      [PCT] public async Task the_endpoint_closes_a_connection_that_the_client_has_not_closed_five_seconds_later()
      {
         Clock.Advance(ClientCloseTimeout);
         await _stopTask.WaitAsync(TimeoutToken);
         (await _connection.CountBytesUntilDisconnectAsync(TimeoutToken)).Must().Be(0);
      }
   }
}
