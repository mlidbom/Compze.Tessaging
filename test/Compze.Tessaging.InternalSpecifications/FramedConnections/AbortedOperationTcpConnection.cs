using System.Net.Sockets;

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

sealed class AbortedOperationTcpConnection : TcpConnectionDouble
{
   internal enum Operation { Read, Write }

   readonly Operation _aborted;
   readonly TaskCompletionSource _pendingOperation = new(TaskCreationOptions.RunContinuationsAsynchronously);

   internal AbortedOperationTcpConnection(NetworkStream connection, Operation aborted) : base(connection) => _aborted = aborted;

   internal Task OperationAwaitingCancellation => _pendingOperation.Task;

   public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
   {
      if(_aborted == Operation.Read) await AbortOnceCancelledAsync(cancellationToken);
      return await base.ReadAsync(buffer, cancellationToken);
   }

   public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
   {
      if(_aborted == Operation.Write) await AbortOnceCancelledAsync(cancellationToken);
      await base.WriteAsync(buffer, cancellationToken);
   }

   async Task AbortOnceCancelledAsync(CancellationToken cancellationToken)
   {
      _pendingOperation.TrySetResult();
      await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
      throw CreateAbortedException();
   }

   internal static IOException CreateAbortedException()
   {
      var aborted = new SocketException((int)SocketError.OperationAborted);
      return new IOException($"Unable to transfer data on the transport connection: {aborted.Message}.", aborted);
   }
}
