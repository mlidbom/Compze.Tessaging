using Compze.Tests.Infrastructure.Matrix;
using System.IO.Pipes;
using System.Net.Sockets;
using Compze.Threading.Tasks;
using Compze.Internals.Testing;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tests.Infrastructure.Net;

namespace Compze.Tessaging.Tests.Infrastructure.Matrix;

public sealed class NonRespondingPeer : IAsyncDisposable
{
   readonly NamedPipeServerStream? _pipe;
   readonly TcpListener? _listener;
   TcpClient? _connection;

   public EndpointAddress Address { get; }

   NonRespondingPeer(NamedPipeServerStream? pipe, TcpListener? listener, EndpointAddress address)
   {
      _pipe = pipe;
      _listener = listener;
      Address = address;
   }

   public static NonRespondingPeer StartListeningOnMatrixTransport()
   {
      if(TestEnv.Transport == MatrixTransport.NamedPipes)
      {
         var pipeName = TestTransportProtocol.CreateUniquePipeName();
         return new NonRespondingPeer(new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous),
                                             null,
                                             new EndpointAddress(new Uri($"compze.pipe://localhost/{pipeName}")));
      }

      var listener = EphemeralPortTcpListener.StartOnLoopback();
      return new NonRespondingPeer(null, listener, new EndpointAddress(new Uri($"compze.tcp://{listener.LocalEndpoint}/")));
   }

   public async Task AwaitRequestAsync(CancellationToken cancellationToken)
   {
      Stream stream;
      if(_pipe != null)
      {
         await _pipe.WaitForConnectionAsync(cancellationToken).caf();
         stream = _pipe;
      }
      else
      {
         _connection = await _listener!.AcceptTcpClientAsync(cancellationToken).caf();
         stream = _connection.GetStream();
      }

      await stream.ReadExactlyAsync(new byte[1], cancellationToken).caf();
   }

   public async ValueTask DisposeAsync()
   {
      _connection?.Dispose();
      _listener?.Dispose();
      if(_pipe != null) await _pipe.DisposeAsync().caf();
   }
}
