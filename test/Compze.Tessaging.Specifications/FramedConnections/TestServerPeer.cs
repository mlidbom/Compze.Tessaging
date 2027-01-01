using System.IO.Pipes;
using System.Net.Sockets;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tests.Infrastructure.Net;

namespace Compze.Tessaging.Specifications.FramedConnections;

abstract class TestServerPeer : IAsyncDisposable
{
   internal static TestServerPeer CreateForCurrentTransport() =>
      FramedConnectionWire.UsesNamedPipes ? new NamedPipePeer() : new TcpPeer();

   internal abstract EndpointAddress Address { get; }

   internal EndpointId EndpointId { get; } = EndpointId.New();
   internal Guid InstanceId { get; private set; } = Guid.CreateVersion7();

   ///<summary>From now on, the peer accepts connections as the next process of its endpoint.</summary>
   internal void BecomeNextProcess() => InstanceId = Guid.CreateVersion7();

   protected abstract Task AcceptConnectionAsync(CancellationToken token);

   internal abstract Stream Connection { get; }

   internal abstract void DropConnection();

   public abstract ValueTask DisposeAsync();

   internal async Task AcceptConnectionAndReadIntroductionAsync(CancellationToken token)
   {
      await AcceptConnectionAsync(token);
      await Connection.ReadExactlyAsync(new byte[FramedConnectionWire.Preface.Length + FramedConnectionWire.IntroductionLength], token);
   }

   internal async Task AwaitConnectionClosedByClientAsync(CancellationToken token)
   {
      if(await Connection.ReadAsync(new byte[1], token) != 0) throw new InvalidOperationException("The client said more on the connection, where it was to close it.");
      DropConnection();
   }

   internal async Task AcceptExchangesAsync(ushort window, CancellationToken token)
   {
      await AcceptConnectionAndReadIntroductionAsync(token);
      await Connection.WriteAsync((byte[])[..FramedConnectionWire.Preface, ..FramedConnectionWire.EncodeAcceptance(window, EndpointId, InstanceId)], token);
   }

   internal Task WriteStopNoticeAsync(CancellationToken token) => FramedConnectionWire.WriteStopNoticeAsync(Connection, token);

   internal Task<ulong> ReadCancellationAsync(CancellationToken token) => FramedConnectionWire.ReadCancellationAsync(Connection, token);

   internal Task<ulong> ReadRequestIdAsync(CancellationToken token) => FramedConnectionWire.ReadRequestIdAsync(Connection, token);
   internal Task<(ulong Id, string Text)> ReadRequestAsync(CancellationToken token) => FramedConnectionWire.ReadRequestAsync(Connection, token);

   internal Task WriteFrameAsync(byte kind, byte code, ulong exchangeId, Action<BinaryWriter> extensionsAndPayload, CancellationToken token) =>
      FramedConnectionWire.WriteFrameAsync(Connection, kind, code, exchangeId, extensionsAndPayload, token);

   sealed class NamedPipePeer : TestServerPeer
   {
      readonly string _pipeName = TestTransportProtocol.CreateUniquePipeName();
      readonly NamedPipeServerStream _pipe;

      internal NamedPipePeer() => _pipe = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

      internal override EndpointAddress Address => new(new Uri($"compze.pipe://localhost/{_pipeName}"));
      protected override Task AcceptConnectionAsync(CancellationToken token) => _pipe.WaitForConnectionAsync(token);
      internal override Stream Connection => _pipe;
      internal override void DropConnection() => _pipe.Disconnect();
      public override ValueTask DisposeAsync() => _pipe.DisposeAsync();
   }

   sealed class TcpPeer : TestServerPeer
   {
      readonly TcpListener _listener = EphemeralPortTcpListener.StartOnLoopback();
      NetworkStream? _connection;

      internal override EndpointAddress Address => new(new Uri($"compze.tcp://{_listener.LocalEndpoint}"));

      protected override async Task AcceptConnectionAsync(CancellationToken token) =>
         _connection = new NetworkStream(await _listener.AcceptSocketAsync(token), ownsSocket: true);

      internal override Stream Connection => _connection ?? throw new InvalidOperationException("The peer has accepted no connection.");
      internal override void DropConnection() => Connection.Dispose();

      public override async ValueTask DisposeAsync()
      {
         if(_connection != null) await _connection.DisposeAsync();
         _listener.Dispose();
      }
   }
}
