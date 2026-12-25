using System.Net.Sockets;
using Compze.Internals.Logging;
using Compze.Threading.Tasks;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.FramedConnections;

namespace Compze.Tessaging._internal.Transport;

sealed class ServerConnectionStream : Stream
{
   readonly Stream _connection;
   volatile bool _closedByServer;

   internal ServerConnectionStream(Stream connection) => _connection = connection;

   public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
   {
      try { return await _connection.ReadAsync(buffer, cancellationToken).caf(); }
      catch(Exception interrupted) when(_closedByServer) { throw new ServerClosedConnectionException(interrupted); }
      catch(Exception interrupted) when(IsUnreportedCancellation(interrupted, cancellationToken)) { throw CreateCancellation(interrupted, cancellationToken); }
   }

   public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
   {
      try { await _connection.WriteAsync(buffer, cancellationToken).caf(); }
      catch(Exception interrupted) when(_closedByServer) { throw new ServerClosedConnectionException(interrupted); }
      catch(Exception interrupted) when(IsUnreportedCancellation(interrupted, cancellationToken)) { throw CreateCancellation(interrupted, cancellationToken); }
   }

   static bool IsUnreportedCancellation(Exception failure, CancellationToken cancellationToken) => cancellationToken.IsCancellationRequested && failure is not OperationCanceledException;

   OperationCanceledException CreateCancellation(Exception failure, CancellationToken cancellationToken)
   {
      this.Log().Debug($"A cancelled read or write on a connection failed with {failure.GetType().Name}: {failure.Message}");
      return new OperationCanceledException("The server had cancelled the read or the write.", failure, cancellationToken);
   }

   public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

   public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

   protected override void Dispose(bool disposing)
   {
      if(disposing)
      {
         _closedByServer = true;
         _connection.Dispose();
      }
      base.Dispose(disposing);
   }

   public override bool CanRead => true;
   public override bool CanWrite => true;
   public override bool CanSeek => false;
   public override void Flush() => _connection.Flush();
   public override Task FlushAsync(CancellationToken cancellationToken) => _connection.FlushAsync(cancellationToken);
   public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
   public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
   public override long Length => throw new NotSupportedException();
   public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
   public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
   public override void SetLength(long value) => throw new NotSupportedException();
}
