using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._private.Transport.FramedConnections;
using Compze.Threading;

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

///<summary>Opens a connection to a peer that accepts it, which a specification uses to have the client close the connection just as the<br/>
/// negotiation ends: the read that ends the negotiation gets the peer's last bytes only once the client has closed the connection.</summary>
///<remarks>A close can catch any connection at that moment, once the read has its bytes and before the client has recorded that it<br/>
/// negotiated. Without this opener the moment lasts a few instructions, and only a race finds it.</remarks>
sealed class ClosedAsNegotiationEndsOpener : IConnectionOpener
{
   public Stream OpenConnection(EndpointAddress address, CancellationToken cancellationToken) => new Connection();

   sealed class Connection : Stream
   {
      const byte Window = 64;
      static readonly byte[] Acceptance = [(byte)'C', (byte)'P', (byte)'Z', (byte)'E', ExchangeFraming.Version, Window, 0];

      readonly IAwaitableMonitor _state = IAwaitableMonitor.New();
      bool _closed;
      int _bytesRead;

      public override int Read(Span<byte> buffer)
      {
         ObjectDisposedException.ThrowIf(_bytesRead == Acceptance.Length, this);
         if(_bytesRead + buffer.Length == Acceptance.Length) _state.Await(() => _closed);
         Acceptance.AsSpan(_bytesRead, buffer.Length).CopyTo(buffer);
         _bytesRead += buffer.Length;
         return buffer.Length;
      }

      public override void Write(ReadOnlySpan<byte> buffer) => ObjectDisposedException.ThrowIf(_bytesRead == Acceptance.Length, this);

      protected override void Dispose(bool disposing)
      {
         if(disposing) _state.Update(() => { _closed = true; });
         base.Dispose(disposing);
      }

      public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
      public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
      public override bool CanRead => true;
      public override bool CanWrite => true;
      public override bool CanSeek => false;
      public override void Flush() {}
      public override long Length => throw new NotSupportedException();
      public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
      public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
      public override void SetLength(long value) => throw new NotSupportedException();
   }
}
