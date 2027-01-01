using System.Buffers.Binary;
using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Specifications.FramedConnections;
using Compze.Tests.Infrastructure.Net;

namespace Compze.Tessaging.Specifications.BestEffort;

sealed class FramedDeliveryRelay : DeliveryRelay
{
   static readonly TimeSpan PipeConnectTimeout = TimeSpan.FromSeconds(2);

   readonly TcpListener? _tcp;
   readonly string? _pipe;
   readonly Task _listening;
   internal override EndpointAddress Address { get; }

   internal FramedDeliveryRelay(EndpointAddress? destination) : base(destination)
   {
      if(FramedConnectionWire.UsesNamedPipes)
      {
         _pipe = TestTransportProtocol.CreateUniquePipeName();
         Address = new(new Uri($"compze.pipe://localhost/{_pipe}"));
      }
      else
      {
         _tcp = EphemeralPortTcpListener.StartOnLoopback();
         Address = new(new Uri($"compze.tcp://{_tcp.LocalEndpoint}"));
      }
      _listening = ListenAsync();
   }

   async Task ListenAsync()
   {
      var connections = new List<Task>();
      try
      {
         while(!Stopping.IsCancellationRequested)
         {
            var client = await AcceptConnectionUntilStoppedAsync(Stopping);
            if(client == null) return;
            connections.Add(ForwardAsync(client, Stopping));
         }
      }
      finally { await Task.WhenAll(connections); }
   }

   async Task<Stream?> AcceptConnectionUntilStoppedAsync(CancellationToken stopping)
   {
      if(_tcp != null)
      {
         Socket socket;
         try { socket = await _tcp.AcceptSocketAsync(stopping); }
#pragma warning disable CA1031 // Disposal ended the accept, whatever exception the socket throws because of it.
         catch(Exception) when(stopping.IsCancellationRequested) { return null; }
#pragma warning restore CA1031
         return new NetworkStream(socket, ownsSocket: true);
      }

      var pipe = new NamedPipeServerStream(_pipe!, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
      try { await pipe.WaitForConnectionAsync(stopping); return pipe; }
#pragma warning disable CA1031 // Disposal ended the wait, whatever exception the pipe throws because of it.
      catch(Exception) when(stopping.IsCancellationRequested) { await pipe.DisposeAsync(); return null; }
#pragma warning restore CA1031
      catch { await pipe.DisposeAsync(); throw; }
   }

   async Task ForwardAsync(Stream client, CancellationToken relayStopping)
   {
      await using var ownedClient = client;
      var allConnectionsCancellationToken = ConnectionsCancellationToken;
      using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(relayStopping, allConnectionsCancellationToken);
      var connectionCancellationToken = linkedCancellation.Token;
      try
      {
         if(await AwaitEndOfBlockedConnectionAsync(relayStopping)) return;
         var destination = (await AwaitDestinationAsync(connectionCancellationToken)).Uri;
         if(_tcp != null)
         {
            using var tcp = new TcpClient();
            try { await tcp.ConnectAsync(IPAddress.Loopback, destination.Port, connectionCancellationToken); }
#pragma warning disable CA1031 // The relay is ending this connection, and with it the pending connect, whatever exception the socket throws because of it.
            catch(Exception) when(IsEnding()) { return; }
#pragma warning restore CA1031
            catch(SocketException connectFailure) when(connectFailure.SocketErrorCode is SocketError.ConnectionRefused or SocketError.ConnectionReset) { return; } //Nothing listens at the destination any more. A listener that closes during the connect resets it.
            await ForwardExchangesAsync(tcp.GetStream());
         }
         else
         {
            await using var pipe = new NamedPipeClientStream(".", destination.AbsolutePath.Trim('/'), PipeDirection.InOut, PipeOptions.Asynchronous);
            try { await pipe.ConnectAsync(PipeConnectTimeout, connectionCancellationToken); }
#pragma warning disable CA1031 // The relay is ending this connection, and with it the pending connect, whatever exception the pipe throws because of it.
            catch(Exception) when(IsEnding()) { return; }
#pragma warning restore CA1031
            catch(TimeoutException) { return; } //Nothing listens at the destination any more.
            await ForwardExchangesAsync(pipe);
         }
      }
      catch(IOException) {} //One end closed its connection, or its process ended. TCP reports a reset if there were still unread bytes.
      catch(OperationCanceledException) when(IsEnding()) {}

      //Checks the original tokens, because an operation that they cancel can end before the token that is linked to them has been
      //cancelled.
      bool IsEnding() => relayStopping.IsCancellationRequested || allConnectionsCancellationToken.IsCancellationRequested;

      async Task ForwardExchangesAsync(Stream server)
      {
         await ForwardBytesAsync(client, server, FramedConnectionWire.Preface.Length + FramedConnectionWire.IntroductionLength, connectionCancellationToken);
         var serverPreface = await ForwardBytesAsync(server, client, FramedConnectionWire.Preface.Length, connectionCancellationToken);
         if(serverPreface[^1] != TestTransportProtocol.Version) return; //An endpoint with another protocol version sends nothing more.
         await ForwardBytesAsync(server, client, FramedConnectionWire.AcceptanceLength, connectionCancellationToken);

         using var forwardingCancellation = CancellationTokenSource.CreateLinkedTokenSource(connectionCancellationToken);
         using var forwardedReplies = new SemaphoreSlim(0);
         var exchange = Exchange.Other;
         var requestDropDecision = Task.FromResult(false);
         var fromClient = ForwardFromClientAsync(forwardingCancellation.Token);
         var fromServer = ForwardFromServerAsync(forwardingCancellation.Token);
         var first = await Task.WhenAny(fromClient, fromServer);
         if(first == fromServer) await requestDropDecision.WaitAsync(connectionCancellationToken); //The client's connection stays open while its request is held, even if the server has closed its end.
         await forwardingCancellation.CancelAsync();
         await Task.WhenAll(fromClient, fromServer).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
         await first;

         //Forwards each request only after it has forwarded the reply to the previous one, so that an interruption also holds the
         //requests that follow.
         async Task ForwardFromClientAsync(CancellationToken cancellationToken)
         {
            while(true)
            {
               var request = await ReadFrameAsync(client, cancellationToken);
               exchange = GetExchangeKind(request);
               if(exchange == Exchange.ExactlyOnceTessages && request[sizeof(int)] == FramedConnectionWire.RequestFrame)
                  foreach(var delivery in ReadExactlyOnceDeliveries(request)) RecordForwardedDelivery(delivery);
               requestDropDecision = ShouldDropAsync(exchange, ExchangePhase.Request, cancellationToken);
               if(await requestDropDecision) return;
               await server.WriteAsync(request, cancellationToken);
               if(request[sizeof(int)] == FramedConnectionWire.RequestFrame) await forwardedReplies.WaitAsync(cancellationToken);
            }
         }

         async Task ForwardFromServerAsync(CancellationToken cancellationToken)
         {
            while(true)
            {
               var frame = await ReadFrameAsync(server, cancellationToken);
               if(frame[sizeof(int)] == FramedConnectionWire.StopNoticeFrame)
               {
                  await client.WriteAsync(frame, cancellationToken);
                  continue;
               }
               if(await ShouldDropAsync(exchange, ExchangePhase.Reply, cancellationToken)) return;
               if(OmittedAdvertisementPart is {} part && exchange == Exchange.Advertisement && frame[5] == FramedConnectionWire.Success)
                  frame = CreateReplyWithoutPart(part, frame);
               await client.WriteAsync(frame, cancellationToken);
               forwardedReplies.Release();
            }
         }
      }
   }

   static IReadOnlyList<ExactlyOnceDelivery> ReadExactlyOnceDeliveries(byte[] request)
   {
      using var reader = new BinaryReader(new MemoryStream(request, sizeof(int) + 2 + sizeof(ulong) + sizeof(ushort), request.Length - (sizeof(int) + 2 + sizeof(ulong) + sizeof(ushort))), Encoding.UTF8);
      ReadString(); //Skips the sender of the deliveries.
      var count = reader.ReadInt32();
      var deliveries = new List<ExactlyOnceDelivery>(count);
      for(var index = 0; index < count; index++) deliveries.Add(ReadOne());
      return deliveries;

      ExactlyOnceDelivery ReadOne()
      {
         var tessageId = Guid.Parse(ReadString());
         for(var field = 0; field < 3; field++) ReadString(); //Skips the type's id, the type's name and the body.
         return new ExactlyOnceDelivery(tessageId, sequenceNumber: reader.ReadInt64(), declaredPredecessor: reader.ReadInt64());
      }

      string ReadString() => Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32()));
   }

   static Exchange GetExchangeKind(byte[] frame) => frame[sizeof(int) + 1] switch
   {
      1 => Exchange.ExactlyOnceTessages,
      7 => Exchange.BestEffortTevent,
      6 => GetDiscoveryExchange(Encoding.UTF8.GetString(frame)),
      _ => Exchange.Other
   };

   static byte[] CreateReplyWithoutPart(string part, byte[] reply)
   {
      // The response header is followed by the empty extension block, then the length-prefixed UTF-8 payload.
      var exchangeId = BinaryPrimitives.ReadUInt64LittleEndian(reply.AsSpan(sizeof(int) + 2));
      const int payloadStart = sizeof(int) + 2 + sizeof(ulong) + sizeof(ushort) + sizeof(int);
      var incomplete = RemovePart(Encoding.UTF8.GetString(reply, payloadStart, reply.Length - payloadStart), part);
      return FramedConnectionWire.EncodeFrame(2, FramedConnectionWire.Success, exchangeId, writer =>
      {
         writer.Write((ushort)0);
         FramedConnectionWire.WriteString(writer, incomplete);
      });
   }

   static async Task<byte[]> ForwardBytesAsync(Stream from, Stream to, int count, CancellationToken token)
   {
      var bytes = new byte[count];
      await from.ReadExactlyAsync(bytes, token);
      await to.WriteAsync(bytes, token);
      return bytes;
   }

   static async Task<byte[]> ReadFrameAsync(Stream from, CancellationToken token)
   {
      var length = new byte[sizeof(int)];
      await from.ReadExactlyAsync(length, token);
      var frame = new byte[sizeof(int) + BinaryPrimitives.ReadInt32LittleEndian(length)];
      length.CopyTo(frame, 0);
      await from.ReadExactlyAsync(frame.AsMemory(sizeof(int)), token);
      return frame;
   }

   protected override async Task StopListeningAsync()
   {
      try { await _listening; }
      finally { _tcp?.Dispose(); }
   }
}
