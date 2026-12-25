using System.Net.Sockets;
using Compze.Tessaging._private.Transport.FramedConnections;

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

sealed class CloseOnReadTcpConnection : TcpConnectionDouble
{
   readonly TaskCompletionSource _pendingRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
   readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
   volatile bool _serverWriteCompleted;
   int _closes;

   internal CloseOnReadTcpConnection(NetworkStream connection) : base(connection) {}

   internal Task ReadAwaitingClose => _pendingRead.Task;

   public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
   {
      if(_serverWriteCompleted)
      {
         _pendingRead.TrySetResult();
         await _closed.Task;
      }
      return await base.ReadAsync(buffer, cancellationToken);
   }

   public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
   {
      await base.WriteAsync(buffer, cancellationToken);
      _serverWriteCompleted = true;
   }

   protected override void Dispose(bool disposing)
   {
      if(disposing && Interlocked.Increment(ref _closes) == 1)
      {
         Connection.Socket.Dispose();
         _closed.TrySetResult();
      }
      else base.Dispose(disposing);
   }
}
