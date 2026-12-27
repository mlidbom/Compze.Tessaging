using System.Net.Sockets;

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

sealed class AbortedOperationTcpConnection : TcpConnectionDouble
{
   internal enum Operation { Read, Write }

   readonly Operation _abortedOperation;
   readonly TaskCompletionSource _pendingOperation = new(TaskCreationOptions.RunContinuationsAsynchronously);

   internal AbortedOperationTcpConnection(NetworkStream connection, Operation abortedOperation) : base(connection) => _abortedOperation = abortedOperation;

   internal Task OperationAwaitingCancellation => _pendingOperation.Task;

   public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
   {
      if(_abortedOperation == Operation.Read) await AbortAfterCancellationAsync(cancellationToken);
      return await base.ReadAsync(buffer, cancellationToken);
   }

   public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
   {
      if(_abortedOperation == Operation.Write) await AbortAfterCancellationAsync(cancellationToken);
      await base.WriteAsync(buffer, cancellationToken);
   }

   async Task AbortAfterCancellationAsync(CancellationToken cancellationToken)
   {
      _pendingOperation.TrySetResult();
      await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
      throw CreateAbortedException();
   }

   internal static IOException CreateAbortedException()
   {
      var socketException = new SocketException((int)SocketError.OperationAborted);
      return new IOException($"Unable to transfer data on the transport connection: {socketException.Message}.", socketException);
   }
}
