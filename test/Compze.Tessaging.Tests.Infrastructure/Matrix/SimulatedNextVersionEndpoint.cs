using Compze.Tests.Infrastructure.Matrix;
using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using Compze.Threading.Tasks;
using Compze.Internals.Testing;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tests.Infrastructure.Net;

namespace Compze.Tessaging.Tests.Infrastructure.Matrix;

public abstract class SimulatedNextVersionEndpoint : IAsyncDisposable
{
   public const byte ProtocolVersion = TestTransportProtocol.Version + 1;

   int _connectionCount;

   public static SimulatedNextVersionEndpoint CreateForMatrixTransport() => TestEnv.Transport switch
   {
      MatrixTransport.NamedPipes => new NamedPipeEndpoint(),
      MatrixTransport.Tcp        => new TcpEndpoint(),
      _                    => throw new NotSupportedException($"No endpoint of a later version is simulated for {TestEnv.Transport}.")
   };

   public abstract EndpointAddress Address { get; }

   public int ConnectionCount => Volatile.Read(ref _connectionCount);

   public abstract ValueTask DisposeAsync();

   void RecordConnection() => Interlocked.Increment(ref _connectionCount);

   sealed class NamedPipeEndpoint : SimulatedNextVersionEndpoint
   {
      readonly string _pipeName = $"Compze.v{ProtocolVersion}.{Guid.NewGuid():N}";
      readonly NamedPipeServerStream _pipe;
      readonly CancellationTokenSource _disposing = new();
      readonly Task _connectionTask;

      internal NamedPipeEndpoint()
      {
         _pipe = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
         _connectionTask = Task.Run(AwaitAndRecordConnectionAsync);
      }

      public override EndpointAddress Address => new(new Uri($"compze.pipe://localhost/{_pipeName}"));

      async Task AwaitAndRecordConnectionAsync()
      {
         try
         {
            await _pipe.WaitForConnectionAsync(_disposing.Token).caf();
         }
#pragma warning disable CA1031 // Disposal ended the wait, whatever exception the pipe throws because of it.
         catch(Exception) when(_disposing.IsCancellationRequested) { return; }
#pragma warning restore CA1031
         RecordConnection();
      }

      public override async ValueTask DisposeAsync()
      {
         await _disposing.CancelAsync().caf();
         await _connectionTask.caf();
         await _pipe.DisposeAsync().caf();
         _disposing.Dispose();
      }
   }

   abstract class SocketEndpoint : SimulatedNextVersionEndpoint
   {
      readonly TcpListener _listener = EphemeralPortTcpListener.StartOnLoopback();
      readonly CancellationTokenSource _disposing = new();
      readonly Task _clientLoop;

      protected SocketEndpoint() => _clientLoop = Task.Run(ServeClientsAsync);

      protected IPEndPoint ListenAddress => (IPEndPoint)_listener.LocalEndpoint;

      protected abstract Task RespondAsync(Stream connection, CancellationToken token);

      async Task ServeClientsAsync()
      {
         while(true)
         {
            Socket client;
            try { client = await _listener.AcceptSocketAsync(_disposing.Token).caf(); }
#pragma warning disable CA1031 // Disposal ended the accept, whatever exception the socket throws because of it.
            catch(Exception) when(_disposing.IsCancellationRequested) { return; }
#pragma warning restore CA1031

            await using var connection = new NetworkStream(client, ownsSocket: true);
            RecordConnection();
            try
            {
               await RespondAsync(connection, _disposing.Token).caf();
               await ReadUntilDisconnectAsync(connection, _disposing.Token).caf();
            }
#pragma warning disable CA1031 // Disposal ended the read or the write, whatever exception the socket throws because of it. On Windows that is sometimes an IOException and not a cancellation.
            catch(Exception) when(_disposing.IsCancellationRequested) { return; }
#pragma warning restore CA1031
         }
      }

      static async Task ReadUntilDisconnectAsync(Stream connection, CancellationToken token)
      {
         var receiveBuffer = new byte[256];
         while(await connection.ReadAsync(receiveBuffer, token).caf() != 0) {}
      }

      public override async ValueTask DisposeAsync()
      {
         await _disposing.CancelAsync().caf();
         await _clientLoop.caf();
         _listener.Dispose();
         _disposing.Dispose();
      }
   }

   sealed class TcpEndpoint : SocketEndpoint
   {
      const int PrefaceLength = 5;

      public override EndpointAddress Address => new(new Uri($"compze.tcp://{ListenAddress}"));

      protected override async Task RespondAsync(Stream connection, CancellationToken token)
      {
         await connection.ReadExactlyAsync(new byte[PrefaceLength], token).caf();
         await connection.WriteAsync(new[] { (byte)'C', (byte)'P', (byte)'Z', (byte)'E', ProtocolVersion }, token).caf();
      }
   }
}
