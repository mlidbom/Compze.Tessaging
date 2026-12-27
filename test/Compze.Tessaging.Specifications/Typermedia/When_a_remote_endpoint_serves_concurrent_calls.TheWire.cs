using System.IO.Pipes;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.FramedConnections;
using Compze.Tessaging.Typermedia;
using Compze.Tessaging.Typermedia.Client;
using static Compze.Must.MustActions;
using System.Text.Json;
using Compze.DependencyInjection;
using Compze.Must;
using Compze.Tests.Infrastructure.XUnit;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging.Specifications.Typermedia;

public partial class When_a_remote_endpoint_serves_concurrent_calls
{
   [PCT] public async Task a_legacy_client_receives_a_protocol_rejection_before_any_request_can_be_dispatched()
   {
      using var timeout = new CancellationTokenSource(CallTimeout);
      await using(var oldClient = await TestClientConnection.OpenAsync(_endpoint.Address!, timeout.Token))
      {
         await oldClient.Stream.WriteAsync(new byte[] { 6 }, timeout.Token);
         try { (await oldClient.Stream.ReadAsync(new byte[1], timeout.Token)).Must().Be(0); }
         catch(IOException) {} //The server closes the connection when it has read the legacy first byte.
      }
      _server.Posts.Must().Be(0);
   }

   [PCT] public async Task a_legacy_pipe_address_is_declined_before_connect()
   {
      Xunit.Assert.SkipUnless(FramedConnectionWire.UsesNamedPipes, "A TCP address does not say which version its server speaks: none of them is a legacy one.");
      var oldName = $"Compze.{Guid.NewGuid():N}";
      await using var oldServer = new NamedPipeServerStream(oldName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
      await using var client = MatrixTypermediaClient.Build(IEndpointRegistry.FromAddresses(new EndpointAddress(new Uri($"compze.pipe://localhost/{oldName}"))),
                                                            registrar => registrar.RequireTessagingSpecificationTypeMappings(), handlerAvailabilityTimeout: TimeSpan.Zero);
      await InvokingAsync(() => client.Navigator.GetAsync(new GreetingTuery())).Must().ThrowAsync<NoHandlerForTypermediaTypeException>();
      oldServer.IsConnected.Must().BeFalse();
   }

   [PCT] public async Task a_reconnected_framed_connection_client_can_cancel_a_queued_request_while_its_old_handlers_still_occupy_the_entire_window()
   {
      var instance = Guid.NewGuid();
      var typeId = _endpoint.ServiceLocator.Resolve<ITypeMap>().GetId(typeof(GreetingTuery)).CanonicalString;
      using var timeout = new CancellationTokenSource(CallTimeout);
      var token = timeout.Token;
      var names = Enumerable.Range(1, 64).Select(id => $"old-{id}").ToArray();
      try
      {
         await using(var first = await TestClientConnection.OpenAsync(_endpoint.Address!, token))
         {
            await first.IntroduceAndAwaitAcceptanceAsync(instance, connectionNumber: 1, token);
            for(var index = 0; index < names.Length; index++) await WriteTueryAsync(first, (ulong)index + 1, names[index]);
            await Task.WhenAll(names.Select(name => _server.Call(name).Entered.Task)).WaitAsync(token);
         }

         await using var next = await TestClientConnection.OpenAsync(_endpoint.Address!, token);
         await next.IntroduceAndAwaitAcceptanceAsync(instance, connectionNumber: 2, token);
         await WriteTueryAsync(next, 1, "next");
         await WriteTueryAsync(next, 2, "cancel before execution");
         await next.WriteFrameAsync(3, 0, 2, writer => writer.Write((ushort)0), token);
         (await next.ReadOutcomeAsync(token)).Must().Be((2UL, FramedConnectionWire.RejectedBeforeExecution));
         _server.Call("next").Entered.Task.IsCompleted.Must().BeFalse();
         _server.Call("cancel before execution").Entered.Task.IsCompleted.Must().BeFalse();

         _server.Call(names[0]).Release.TrySetResult();
         await _server.Call("next").Entered.Task.WaitAsync(token);
         _server.Call("next").Release.TrySetResult();
         (await next.ReadOutcomeAsync(token)).Must().Be((1UL, (byte)1));
      }
      finally { _server.ReleaseAll(); }

      async Task WriteTueryAsync(TestClientConnection connection, ulong id, string name) =>
         await connection.Stream.WriteAsync(FramedConnectionWire.EncodeTueryFrame(id, typeId, nameof(GreetingTuery), JsonSerializer.Serialize(new GreetingTuery { Name = name })), token);
   }

   async Task AcceptConnectionAndReplyToDiscoveryAsync(TestServerPeer peer, ushort window, CancellationToken token, Guid? instance = null)
   {
      await peer.AcceptExchangesAsync(window, token);
      await ReplyToDiscoveryAsync(peer, queryId: await peer.ReadRequestIdAsync(token), token, instance);
   }

   readonly EndpointId _peerId = EndpointId.New();
   readonly Guid _peerInstance = Guid.CreateVersion7();

   async Task ReplyToDiscoveryAsync(TestServerPeer peer, ulong queryId, CancellationToken token, Guid? instance = null)
   {
      var handledType = _endpoint.ServiceLocator.Resolve<ITypeMap>().GetId(typeof(RegisterGreeterTommand)).CanonicalString;
      await peer.WriteFrameAsync(2, FramedConnectionWire.Success, queryId, writer =>
      {
         writer.Write((ushort)0);
         FramedConnectionWire.WriteString(writer, JsonSerializer.Serialize(new
         {
            SubscriptionNotifications = new { InstanceId = instance ?? _peerInstance, PublishersOfInterest = Array.Empty<EndpointId>() },
            Name = "Peer",
            Id = _peerId,
            HandledTessageTypes = new[] { handledType }
         }));
      }, token);
   }

   static Task ReplyAsync(TestServerPeer peer, ulong exchangeId, string greeterName, CancellationToken token) => peer.WriteFrameAsync(2, FramedConnectionWire.Success, exchangeId, writer =>
   {
      writer.Write((ushort)0);
      FramedConnectionWire.WriteString(writer, JsonSerializer.Serialize(new GreeterRegistered { Name = greeterName }));
   }, token);

   [PCT] public async Task a_call_waiting_for_capacity_moves_to_the_replacement_while_the_written_call_stays_unknown()
   {
      await using var peer = TestServerPeer.CreateForCurrentTransport();
      await using var client = MatrixTypermediaClient.Build(peer.Address, registrar => registrar.RequireTessagingSpecificationTypeMappings());
      using var timeout = new CancellationTokenSource(CallTimeout);
      var token = timeout.Token;

      var written = client.Navigator.PostAsync(RegisterGreeterTommand.Create("written"), token);
      await AcceptConnectionAndReplyToDiscoveryAsync(peer, window: 1, token);
      await peer.ReadRequestIdAsync(token);
      var waiting = client.Navigator.PostAsync(RegisterGreeterTommand.Create("waiting"), token);
      waiting.IsCompleted.Must().BeFalse();
      peer.DropConnection();
      await InvokingAsync(() => written.WaitAsync(token)).Must().ThrowAsync<TessageOutcomeUnknownException>();

      await peer.AcceptExchangesAsync(window: 1, token);
      await ReplyAsync(peer, await peer.ReadRequestIdAsync(token), "answered over the replacement", token);
      (await waiting.WaitAsync(token)).Name.Must().Be("answered over the replacement");
   }

   [PCT] public async Task callers_waiting_for_a_retired_handshake_share_one_replacement_connection()
   {
      await using var peer = TestServerPeer.CreateForCurrentTransport();
      await using var client = MatrixTypermediaClient.Build(peer.Address, registrar => registrar.RequireTessagingSpecificationTypeMappings());
      using var timeout = new CancellationTokenSource(CallTimeout);
      var token = timeout.Token;

      //Once a call has failed because its connection was lost, the client knows that the connection is gone, and opens another for the next call.
      var lostCall = client.Navigator.PostAsync(RegisterGreeterTommand.Create("lost"), token);
      await AcceptConnectionAndReplyToDiscoveryAsync(peer, window: 2, token);
      await peer.ReadRequestIdAsync(token);
      peer.DropConnection();
      await InvokingAsync(() => lostCall.WaitAsync(token)).Must().ThrowAsync<TessageOutcomeUnknownException>();

      var first = client.Navigator.PostAsync(RegisterGreeterTommand.Create("first"), token);
      await peer.AcceptConnectionAndReadIntroductionAsync(token);
      var second = client.Navigator.PostAsync(RegisterGreeterTommand.Create("second"), token);
      peer.DropConnection();
      await peer.AcceptExchangesAsync(window: 2, token);

      var calls = new List<(ulong Id, string Name)>();
      while(calls.Count < 2) //The calls arrive in either order, because neither was sent before the other.
      {
         var request = await peer.ReadRequestAsync(token);
         //When the client sent the first call, it may not have discovered yet that its connection was lost. The call then used
         //its only replacement connection, and that is the one that was dropped. So the call now waits until discovery has found
         //that the peer can be reached.
         if(request.Text.Contains("EndpointInformationQuery", StringComparison.Ordinal)) await ReplyToDiscoveryAsync(peer, request.Id, token);
         else calls.Add((request.Id, request.Text.Contains("\"first\"", StringComparison.Ordinal) ? "first" : "second"));
      }
      calls.Select(it => it.Name).Order(StringComparer.Ordinal).Must().SequenceEqual(["first", "second"]);
      foreach(var call in Enumerable.Reverse(calls)) await ReplyAsync(peer, call.Id, call.Name, token);
      (await first.WaitAsync(token)).Name.Must().Be("first");
      (await second.WaitAsync(token)).Name.Must().Be("second");
   }
}
