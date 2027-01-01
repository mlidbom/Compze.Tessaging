using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._private.Transport.FramedConnections;
using Compze.Threading;

namespace Compze.Tessaging.InternalSpecifications.FramedConnections;

sealed class CloseAtNegotiationEndConnectionOpener : IConnectionOpener
{
   public Stream OpenConnection(EndpointAddress address, CancellationToken cancellationToken) => new Connection();

   sealed class Connection : Stream
   {
      const byte Window = 64;
      static readonly byte[] Acceptance = [(byte)'C', (byte)'P', (byte)'Z', (byte)'E', ExchangeFraming.Version, ..new ExchangeFraming.Acceptance(Window, EndpointInstance.Create(EndpointId.New())).Encoded];

      readonly IAwaitableMonitor _state = IAwaitableMonitor.New();
      bool _isClosed;
      int _bytesRead;

      public override int Read(Span<byte> buffer)
      {
         ObjectDisposedException.ThrowIf(_bytesRead == Acceptance.Length, this);
         if(_bytesRead + buffer.Length == Acceptance.Length) _state.Await(() => _isClosed);
         Acceptance.AsSpan(_bytesRead, buffer.Length).CopyTo(buffer);
         _bytesRead += buffer.Length;
         return buffer.Length;
      }

      public override void Write(ReadOnlySpan<byte> buffer) => ObjectDisposedException.ThrowIf(_bytesRead == Acceptance.Length, this);

      protected override void Dispose(bool disposing)
      {
         if(disposing) _state.Update(() => { _isClosed = true; });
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
