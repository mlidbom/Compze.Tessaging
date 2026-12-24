using System.Net.Sockets;
using Compze.Tessaging._private.Transport.FramedConnections;

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

///<summary>The server's end of a TCP connection, which a specification uses to have the server close the connection just as<br/>
/// a read on it begins: once the server has written to the connection, as it does when it accepts it, the server's next read<br/>
/// waits until the server closes the connection. That close closes the connection's socket alone, and lets the read go on<br/>
/// into the <see cref="NetworkStream"/>, which finds itself open and its socket closed.</summary>
///<remarks>A close on another thread, such as <see cref="FramedConnectionServer"/>'s close of a connection that a newer one<br/>
/// supersedes, can catch a read at that moment in production too: the read has checked that the <see cref="NetworkStream"/><br/>
/// is open, and the close closes the socket before the read reaches it. The read then fails with an <see cref="IOException"/><br/>
/// wrapping the socket's <see cref="ObjectDisposedException"/>, as one did in CI. Without this stream the moment lasts a few<br/>
/// instructions, and only a race finds it.</remarks>
///<remarks>A later close, such as the one the server makes once it has stopped serving the connection, closes the stream.</remarks>
sealed class CloseOnReadTcpConnection : TcpConnectionDouble
{
   readonly TaskCompletionSource _pendingRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
   readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
   volatile bool _serverWriteCompleted;
   int _closes;

   internal CloseOnReadTcpConnection(NetworkStream connection) : base(connection) {}

   ///<summary>Completes once a read of the server's waits for the server to close the connection.</summary>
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
