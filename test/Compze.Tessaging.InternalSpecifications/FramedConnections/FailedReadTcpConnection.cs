using System.Net.Sockets;

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

sealed class FailedReadTcpConnection : TcpConnectionDouble
{
   readonly SocketError _error;
   readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

   internal FailedReadTcpConnection(NetworkStream connection, SocketError error) : base(connection) => _error = error;

   internal Task Closed => _closed.Task;

   public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
   {
      var failure = new SocketException((int)_error);
      return ValueTask.FromException<int>(new IOException($"Unable to read data from the transport connection: {failure.Message}.", failure));
   }

   protected override void Dispose(bool disposing)
   {
      base.Dispose(disposing);
      if(disposing) _closed.TrySetResult();
   }
}
