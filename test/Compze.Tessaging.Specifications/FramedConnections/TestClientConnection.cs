using System.Buffers.Binary;
using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using Compze.Must;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging.Specifications.FramedConnections;

sealed class TestClientConnection : IAsyncDisposable
{
   internal Stream Stream { get; }

   TestClientConnection(Stream stream) => Stream = stream;

   internal static async Task<TestClientConnection> OpenAsync(EndpointAddress address, CancellationToken token) =>
      new(FramedConnectionWire.UsesNamedPipes ? await ConnectPipeAsync(address, token) : await ConnectSocketAsync(address, token));

   internal async Task IntroduceAsync(Guid clientInstance, ulong connectionNumber, CancellationToken token)
   {
      await Stream.WriteAsync(FramedConnectionWire.Preface, token);
      await Stream.WriteAsync(FramedConnectionWire.EncodeIntroduction(clientInstance, connectionNumber), token);
   }

   internal async Task<byte[]> ReadPrefaceAsync(CancellationToken token)
   {
      var preface = new byte[FramedConnectionWire.Preface.Length];
      await Stream.ReadExactlyAsync(preface, token);
      return preface;
   }

   internal async Task ReadAcceptanceAsync(CancellationToken token)
   {
      var preface = FramedConnectionWire.Preface;
      var acceptance = new byte[preface.Length + FramedConnectionWire.AcceptanceLength];
      await Stream.ReadExactlyAsync(acceptance, token);
      acceptance.Take(preface.Length).Must().SequenceEqual(preface);
      BinaryPrimitives.ReadUInt16LittleEndian(acceptance.AsSpan(preface.Length)).Must().Be(FramedConnectionWire.Window);
   }

   internal async Task IntroduceAndAwaitAcceptanceAsync(Guid clientInstance, ulong connectionNumber, CancellationToken token)
   {
      await IntroduceAsync(clientInstance, connectionNumber, token);
      await ReadAcceptanceAsync(token);
   }

   internal Task WriteFrameAsync(byte kind, byte code, ulong exchangeId, Action<BinaryWriter> extensionsAndPayload, CancellationToken token) =>
      FramedConnectionWire.WriteFrameAsync(Stream, kind, code, exchangeId, extensionsAndPayload, token);

   internal Task ReadStopNoticeAsync(CancellationToken token) => FramedConnectionWire.ReadStopNoticeAsync(Stream, token);

   internal Task<(ulong Id, byte Outcome)> ReadOutcomeAsync(CancellationToken token) => FramedConnectionWire.ReadOutcomeAsync(Stream, token);

   internal async Task<int> CountBytesUntilDisconnectAsync(CancellationToken token)
   {
      var bytesRead = 0;
      var buffer = new byte[256];
      try
      {
         while(await Stream.ReadAsync(buffer, token) is var count and not 0) bytesRead += count;
      }
      catch(IOException) {} //If the endpoint closes a connection without having read everything that this client sent, the read ends with an exception and not with the end of the stream.
      return bytesRead;
   }

   public ValueTask DisposeAsync() => Stream.DisposeAsync();

   static async Task<Stream> ConnectSocketAsync(EndpointAddress address, CancellationToken token)
   {
#pragma warning disable CA2000 // The returned stream owns the socket and closes it when it is disposed. The catch closes a socket that never connected. The analyzer can't follow this ownership.
      var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
#pragma warning restore CA2000
      try
      {
         await socket.ConnectAsync(IPAddress.Parse(address.Uri.Host), address.Uri.Port, token);
         return new NetworkStream(socket, ownsSocket: true);
      }
      catch
      {
         socket.Dispose();
         throw;
      }
   }

   static async Task<Stream> ConnectPipeAsync(EndpointAddress address, CancellationToken token)
   {
      var pipe = new NamedPipeClientStream(".", address.Uri.AbsolutePath.Trim('/'), PipeDirection.InOut, PipeOptions.Asynchronous);
      try
      {
         await pipe.ConnectAsync(token);
         return pipe;
      }
      catch
      {
         await pipe.DisposeAsync();
         throw;
      }
   }
}
