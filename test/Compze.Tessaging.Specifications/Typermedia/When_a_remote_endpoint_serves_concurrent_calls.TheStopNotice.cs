using Compze.Must;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.FramedConnections;
using Compze.Tessaging.Tests.Infrastructure.Matrix;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

namespace Compze.Tessaging.Specifications.Typermedia;

///<summary>What a client does once an endpoint has told it that it is stopping. The endpoint is played by hand.</summary>
public partial class When_a_remote_endpoint_serves_concurrent_calls
{
   [PCT] public async Task a_client_with_no_call_in_flight_closes_the_connection_when_the_endpoint_says_that_it_is_stopping()
   {
      await using var peer = TestServerPeer.CreateForCurrentTransport();
      await using var client = MatrixTypermediaClient.Build(peer.Address, registrar => registrar.RequireTessagingSpecificationTypeMappings());
      using var timeout = new CancellationTokenSource(CallTimeout);
      await AcceptConnectionAndAnswerDiscoveryAsync(peer, window: 1, timeout.Token);

      await peer.WriteStopNoticeAsync(timeout.Token);
      await peer.AwaitConnectionClosedByClientAsync(timeout.Token);
   }

   [PCT] public async Task a_client_told_that_the_endpoint_is_stopping_gets_its_replies_and_sends_its_other_calls_to_the_next_process()
   {
      await using var peer = TestServerPeer.CreateForCurrentTransport();
      await using var client = MatrixTypermediaClient.Build(peer.Address, registrar => registrar.RequireTessagingSpecificationTypeMappings());
      using var timeout = new CancellationTokenSource(CallTimeout);
      var token = timeout.Token;

      var first = client.Navigator.PostAsync(RegisterGreeterTommand.Create("first"), token);
      await AcceptConnectionAndAnswerDiscoveryAsync(peer, window: 2, token);
      var firstId = await peer.ReadRequestIdAsync(token);
      var second = client.Navigator.PostAsync(RegisterGreeterTommand.Create("second"), token);
      var secondId = await peer.ReadRequestIdAsync(token);
      var waitingForCapacity = client.Navigator.PostAsync(RegisterGreeterTommand.Create("waiting for capacity"), token);

      await peer.WriteStopNoticeAsync(token);
      await AnswerAsync(peer, firstId, "answered", token);
      (await first.WaitAsync(token)).Name.Must().Be("answered"); //The client reads in order, so it has read the notice.
      var madeLater = client.Navigator.PostAsync(RegisterGreeterTommand.Create("made later"), token);
      await AnswerAsync(peer, secondId, "answered too", token);
      (await second.WaitAsync(token)).Name.Must().Be("answered too");
      await peer.AwaitConnectionClosedByClientAsync(token); //Having sent neither of the other two.

      await AcceptConnectionAndAnswerDiscoveryAsync(peer, window: 2, token, instance: Guid.CreateVersion7());
      for(var call = 0; call < 2; call++) await AnswerAsync(peer, await peer.ReadRequestIdAsync(token), "answered by the next process", token);
      (await waitingForCapacity.WaitAsync(token)).Name.Must().Be("answered by the next process");
      (await madeLater.WaitAsync(token)).Name.Must().Be("answered by the next process");
   }

   [PCT] public async Task a_call_that_was_never_sent_since_the_endpoint_is_stopping_says_so_when_it_waits_for_no_next_process()
   {
      await using var peer = TestServerPeer.CreateForCurrentTransport();
      await using var client = MatrixTypermediaClient.Build(IEndpointRegistry.FromAddresses(peer.Address), registrar => registrar.RequireTessagingSpecificationTypeMappings(), handlerAvailabilityTimeout: TimeSpan.Zero);
      using var timeout = new CancellationTokenSource(CallTimeout);
      var token = timeout.Token;

      var inFlight = client.Navigator.PostAsync(RegisterGreeterTommand.Create("in flight"), token);
      await AcceptConnectionAndAnswerDiscoveryAsync(peer, window: 1, token);
      var inFlightId = await peer.ReadRequestIdAsync(token);
      var neverSent = client.Navigator.PostAsync(RegisterGreeterTommand.Create("never sent"), token);

      await peer.WriteStopNoticeAsync(token);
      var failure = (await InvokingAsync(() => neverSent.WaitAsync(token)).Must().ThrowAsync<HandlerUnavailableException>()).Which;
      (failure.InnerException is EndpointStoppingBeforeExecutionException).Must().BeTrue();

      await AnswerAsync(peer, inFlightId, "answered", token);
      (await inFlight.WaitAsync(token)).Name.Must().Be("answered");
      await peer.AwaitConnectionClosedByClientAsync(token);
   }

   [PCT] public async Task a_client_told_that_the_endpoint_is_stopping_still_tells_it_when_a_caller_cancels_a_call_in_flight()
   {
      await using var peer = TestServerPeer.CreateForCurrentTransport();
      await using var client = MatrixTypermediaClient.Build(peer.Address, registrar => registrar.RequireTessagingSpecificationTypeMappings());
      using var timeout = new CancellationTokenSource(CallTimeout);
      var token = timeout.Token;

      using var caller = new CancellationTokenSource();
      var cancelled = client.Navigator.PostAsync(RegisterGreeterTommand.Create("cancelled"), caller.Token);
      await AcceptConnectionAndAnswerDiscoveryAsync(peer, window: 2, token);
      var cancelledId = await peer.ReadRequestIdAsync(token);
      var answered = client.Navigator.PostAsync(RegisterGreeterTommand.Create("answered"), token);
      var answeredId = await peer.ReadRequestIdAsync(token);
      await peer.WriteStopNoticeAsync(token);
      await AnswerAsync(peer, answeredId, "answered", token);
      await answered.WaitAsync(token);

      await caller.CancelAsync();
      (await peer.ReadCancellationAsync(token)).Must().Be(cancelledId);
      await InvokingAsync(() => cancelled.WaitAsync(token)).Must().ThrowAsync<RemoteCallCanceledException>();
      await AnswerAsync(peer, cancelledId, "answered in vain", token);
      await peer.AwaitConnectionClosedByClientAsync(token);
   }
}
