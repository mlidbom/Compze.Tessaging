using System.Net.Sockets;

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

///<summary>The server's end of a TCP connection, which a specification uses to have the server cancel a read or a write just as it<br/>
/// begins: the server's first one waits until the server cancels it, and then fails with an <see cref="IOException"/> wrapping the<br/>
/// socket's <see cref="SocketError.OperationAborted"/>, not with an <see cref="OperationCanceledException"/>.</summary>
///<remarks>So a cancelled read or write of a <see cref="NetworkStream"/> now and then fails on Windows. .NET starts the operation, has<br/>
/// Windows abort it once its token is cancelled, and looks at the token when the operation ends, to report the abort as the<br/>
/// cancellation. But an operation aborted before the call that starts it has returned ends within that call, where .NET doesn't look<br/>
/// at the token. Of the operations cancelled at about the moment they began, about one in 7,000 failed so (measured 2026-12-24). One<br/>
/// did in CI, and stopped its endpoint.</remarks>
sealed class AbortedOperationTcpConnection : TcpConnectionDouble
{
   internal enum Operation { Read, Write }

   readonly Operation _aborted;
   readonly TaskCompletionSource _pendingOperation = new(TaskCreationOptions.RunContinuationsAsynchronously);

   ///<summary>The server's end of <paramref name="connection"/>, on which the server's first <paramref name="aborted"/> is cancelled just<br/>
   /// as it begins.</summary>
   internal AbortedOperationTcpConnection(NetworkStream connection, Operation aborted) : base(connection) => _aborted = aborted;

   ///<summary>Completes once the operation to be aborted waits for the server to cancel it.</summary>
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

   ///<summary>What a cancelled read or write that ends within the call that starts it fails with.</summary>
   internal static IOException CreateAbortedException()
   {
      var aborted = new SocketException((int)SocketError.OperationAborted);
      return new IOException($"Unable to transfer data on the transport connection: {aborted.Message}.", aborted);
   }
}
