using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Compze.Threading;
using Microsoft.Win32.SafeHandles;

namespace Compze.Tessaging._private.Transport.NamedPipes;

[SupportedOSPlatform("windows")]
sealed partial class OverlappedPipeStream : Stream
{
   static readonly WaitTimeout CancellationRetryInterval = WaitTimeout.Milliseconds(1);

   readonly NamedPipeClientStream _pipe;
   readonly SafeFileHandle _handle;
   readonly IAwaitableMonitor _monitor = IAwaitableMonitor.New();
   int _pendingOperations;
   bool _disposed;

   internal OverlappedPipeStream(NamedPipeClientStream connectedPipe)
   {
      _pipe = connectedPipe;
      _handle = new SafeFileHandle(connectedPipe.SafePipeHandle.DangerousGetHandle(), ownsHandle: false);
   }

   public override int Read(Span<byte> buffer)
   {
      StartOperation();
      try { return RandomAccess.Read(_handle, buffer, fileOffset: 0); }
      catch(Exception cancelled) when(IsDisposalCancellation(cancelled)) { throw CreatePipeClosedException(cancelled); }
      finally { EndOperation(); }
   }

   public override void Write(ReadOnlySpan<byte> buffer)
   {
      StartOperation();
      try { RandomAccess.Write(_handle, buffer, fileOffset: 0); }
      catch(Exception cancelled) when(IsDisposalCancellation(cancelled)) { throw CreatePipeClosedException(cancelled); }
      finally { EndOperation(); }
   }

   void StartOperation() => _monitor.Update(() =>
   {
      ObjectDisposedException.ThrowIf(_disposed, this);
      _pendingOperations++;
   });

   void EndOperation() => _monitor.Update(() => { _pendingOperations--; });

   bool IsDisposalCancellation(Exception failure) => failure is OperationCanceledException or IOException && _monitor.Read(() => _disposed);

   static IOException CreatePipeClosedException(Exception cancelled) => new("The pipe was closed during a read or a write.", cancelled);

   protected override void Dispose(bool disposing)
   {
      if(disposing && TryMarkDisposed())
      {
         while(!_monitor.TryAwait(() => _pendingOperations == 0, waitTimeout: CancellationRetryInterval))
            CancelIoEx(_handle, IntPtr.Zero);
         _handle.Dispose();
         _pipe.Dispose();
      }
      base.Dispose(disposing);
   }

   bool TryMarkDisposed() => _monitor.Update(() =>
   {
      if(_disposed) return false;
      _disposed = true;
      return true;
   });

   [LibraryImport("kernel32.dll", SetLastError = true)]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   [return: MarshalAs(UnmanagedType.Bool)]
   private static partial bool CancelIoEx(SafeHandle file, IntPtr overlapped);

   public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
   public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
   public override void Flush() {}
   public override bool CanRead => true;
   public override bool CanWrite => true;
   public override bool CanSeek => false;
   public override long Length => throw new NotSupportedException();
   public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
   public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
   public override void SetLength(long value) => throw new NotSupportedException();
}
