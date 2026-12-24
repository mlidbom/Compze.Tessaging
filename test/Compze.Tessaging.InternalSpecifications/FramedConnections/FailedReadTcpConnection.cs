using System.Net.Sockets;

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

///<summary>The server's end of a TCP connection whose reads fail, at once, although neither the server nor the client ended the<br/>
/// connection: as when the operating system has no buffer space left.</summary>
sealed class FailedReadTcpConnection : TcpConnectionDouble
{
   internal FailedReadTcpConnection(NetworkStream connection) : base(connection) {}

   public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.FromException<int>(CreateFailure());

   internal static IOException CreateFailure()
   {
      var noBufferSpace = new SocketException((int)SocketError.NoBufferSpaceAvailable);
      return new IOException($"Unable to transfer data on the transport connection: {noBufferSpace.Message}.", noBufferSpace);
   }
}
