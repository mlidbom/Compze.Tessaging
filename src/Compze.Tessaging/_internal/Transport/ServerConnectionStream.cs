using System.Net.Sockets;
using Compze.Internals.Logging;
using Compze.Threading.Tasks;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.FramedConnections;

namespace Compze.Tessaging._internal.Transport;

///<summary>The server's end of a connection that a client opened: the byte stream the server reads what the client sends from, and<br/>
/// writes what it sends the client to. A read or a write that the server itself ended says so, whatever the transport's stream<br/>
/// threw: once the server has closed the connection, it fails with <see cref="ServerClosedConnectionException"/>, and once the server<br/>
/// has cancelled its token, with an <see cref="OperationCanceledException"/>. Any other failure is the transport's stream's own.<br/>
/// An endpoint's transport server serves its connections through it, and so does Compze.Hosting's registry server, which is why it is<br/>
/// shared with that library.</summary>
///<remarks>What the transport's stream throws does not tell the server's own act from a failure:
///<para>A transport server closes connections under reads and writes on other threads: one that a newer connection of its client<br/>
/// instance supersedes (<see cref="ServerPeer.TrySupersedeWith"/>), one an exchange of which failed, and every one at a forced stop. A<br/>
/// <see cref="NetworkStream"/> then fails a read under way with a <see cref="SocketException"/> for an aborted operation, a read<br/>
/// begun after the close with an <see cref="ObjectDisposedException"/>, and a read that the close catches between its check that<br/>
/// the stream is open and its call to the socket with an <see cref="IOException"/> wrapping the socket's<br/>
/// <see cref="ObjectDisposedException"/>.</para>
///<para>The server cancels its reads and writes when it stops. On Windows, a <see cref="NetworkStream"/> then usually throws an<br/>
/// <see cref="OperationCanceledException"/>. But it fails an operation that is cancelled just as it begins with an<br/>
/// <see cref="IOException"/> wrapping a <see cref="SocketException"/> for an aborted operation: .NET does not look at the token when<br/>
/// Windows has aborted the operation before the call that starts it returns.</para>
///<para>Telling these from a failure by the exception's shape missed the rare ones, and each stopped an endpoint. The server's record<br/>
/// of its own close, and the token it cancelled, miss none.</para></remarks>
///<remarks>What decides is whether the server had closed the connection, or cancelled the token, when the read or the write failed. So a<br/>
/// failure before that stays the failure it is, also when the server stops right after it.</remarks>
///<remarks>The server reads and writes asynchronously only, so the blocking reads and writes are not supported.</remarks>
sealed class ServerConnectionStream : Stream
{
   readonly Stream _connection;
   volatile bool _closedByServer;

   ///<summary>The server's end of <paramref name="connection"/>, a connection its listener accepted, which this owns from here on.</summary>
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

   ///<summary>Whether the server had cancelled the read or the write that failed with <paramref name="failure"/>, which doesn't say so.</summary>
   static bool IsUnreportedCancellation(Exception failure, CancellationToken cancellationToken) => cancellationToken.IsCancellationRequested && failure is not OperationCanceledException;

   ///<summary>The cancellation to report in place of <paramref name="failure"/>, which is logged: a failure with a cause of its own that comes<br/>
   /// at the same moment as the cancellation can't be told from it.</summary>
   OperationCanceledException CreateCancellation(Exception failure, CancellationToken cancellationToken)
   {
      this.Log().Debug($"A cancelled read or write on a connection failed with {failure.GetType().Name}: {failure.Message}");
      return new OperationCanceledException("The server had cancelled the read or the write.", failure, cancellationToken);
   }

   public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

   public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

   ///<summary>Closes the connection, under any read or write under way on it, once it has recorded that the server closed it:<br/>
   /// a read or a write that the close makes fail reads the record as it fails.</summary>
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
