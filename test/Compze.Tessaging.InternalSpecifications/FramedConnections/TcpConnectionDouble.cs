using System.Net.Sockets;

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

///<summary>The server's end of a TCP connection, whose reads or writes a specification has fail at a moment that only a race finds<br/>
/// with a <see cref="NetworkStream"/> alone. What a double doesn't override goes to the <see cref="NetworkStream"/>.</summary>
///<remarks>The server reads and writes asynchronously, so the blocking reads and writes are not supported.</remarks>
abstract class TcpConnectionDouble : Stream
{
   protected NetworkStream Connection { get; }

   protected TcpConnectionDouble(NetworkStream connection) => Connection = connection;

   public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => Connection.ReadAsync(buffer, cancellationToken);
   public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => Connection.WriteAsync(buffer, cancellationToken);
   public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
   public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

   protected override void Dispose(bool disposing)
   {
      if(disposing) Connection.Dispose();
      base.Dispose(disposing);
   }

   public override bool CanRead => true;
   public override bool CanWrite => true;
   public override bool CanSeek => false;
   public override void Flush() => Connection.Flush();
   public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
   public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
   public override long Length => throw new NotSupportedException();
   public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
   public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
   public override void SetLength(long value) => throw new NotSupportedException();
}
