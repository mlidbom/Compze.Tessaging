using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.ExceptionServices;
using System.Text;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Hosting.AcrossMachines._private;

sealed class RegistryConnection : IAsyncDisposable, IDisposable
{
   const int GuidByteCount = 16;

   readonly Stream _stream;

   internal RegistryConnection(Stream stream) => _stream = stream;

   internal void SendRegistryName(string registryName) => new OutboundBuffer().String(registryName).WriteTo(_stream);

   internal Task<string> ReceiveRegistryNameAsync(CancellationToken cancellationToken) => ReceiveStringAsync(cancellationToken);

   internal Task SendAnnouncementsAsync(IReadOnlyCollection<EndpointAnnouncement> announcements, CancellationToken cancellationToken) =>
      OutboundBuffer.FromAnnouncements(announcements).WriteToAsync(_stream, cancellationToken);

   internal void SendAnnouncements(IReadOnlyCollection<EndpointAnnouncement> announcements) => OutboundBuffer.FromAnnouncements(announcements).WriteTo(_stream);

   internal async Task<IReadOnlyList<EndpointAnnouncement>> ReceiveAnnouncementsAsync(CancellationToken cancellationToken)
   {
      var announcements = new List<EndpointAnnouncement>();
      var count = await ReceiveInt32Async(cancellationToken).caf();
      for(var index = 0; index < count; index++)
         announcements.Add(new EndpointAnnouncement(endpointId: new EndpointId(await ReceiveGuidAsync(cancellationToken).caf()),
                                                    address: new EndpointAddress(new Uri(await ReceiveStringAsync(cancellationToken).caf()))));
      return announcements;
   }

   internal IReadOnlyList<EndpointAnnouncement> ReceiveAnnouncements()
   {
      var announcements = new List<EndpointAnnouncement>();
      var count = ReceiveInt32();
      for(var index = 0; index < count; index++)
         announcements.Add(new EndpointAnnouncement(endpointId: new EndpointId(ReceiveGuid()),
                                                    address: new EndpointAddress(new Uri(ReceiveString()))));
      return announcements;
   }

   internal static async Task RunDuplexAsync(Func<CancellationToken, Task> sending, Func<CancellationToken, Task> receiving, CancellationToken cancellationToken)
   {
      using var duplexCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      var sendTask = sending(duplexCancellation.Token);
      var receiveTask = receiving(duplexCancellation.Token);
      await Task.WhenAny(sendTask, receiveTask).caf();
      await duplexCancellation.CancelAsync().caf();
      var duplexTask = Task.WhenAll(sendTask, receiveTask);
      await duplexTask.caf(ConfigureAwaitOptions.SuppressThrowing);
      //Both directions may have failed, but awaiting them throws only one of the exceptions. An IOException only says that the
      //connection ended, so it must not hide a different failure.
      if(duplexTask.Exception?.InnerExceptions.FirstOrDefault(it => it is not IOException) is {} failure) ExceptionDispatchInfo.Throw(failure);
      await duplexTask.caf(); //If one direction failed, this throws its exception and not the cancellation that then ended the other direction.
   }

   internal void RunDuplex(Action<CancellationToken> sending, Action<CancellationToken> receiving, CancellationToken cancellationToken)
   {
      using var duplexCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      using var closing = duplexCancellation.Token.Register(_stream.Dispose);
      ExceptionDispatchInfo? firstFailure = null;
      var sendingThread = new Thread(() => RunDirection(sending)) { IsBackground = true, Name = "Compze.Hosting registry connection: sending" };
      sendingThread.Start();
      RunDirection(receiving);
      sendingThread.Join();
      cancellationToken.ThrowIfCancellationRequested();
      firstFailure?.Throw();
      return;

#pragma warning disable CA1031 // Runs one direction until it ends. Sending runs on its own thread. When one direction ends, the stream is closed, which makes the other one throw too. That is expected: only the first exception is rethrown, on the calling thread.
      void RunDirection(Action<CancellationToken> direction)
      {
         try { direction(duplexCancellation.Token); }
         catch(Exception exception) { Interlocked.CompareExchange(ref firstFailure, ExceptionDispatchInfo.Capture(exception), null); }
         finally { duplexCancellation.Cancel(); }
      }
#pragma warning restore CA1031
   }

   public ValueTask DisposeAsync() => _stream.DisposeAsync();

   public void Dispose() => _stream.Dispose();

   int ReceiveInt32() => BinaryPrimitives.ReadInt32LittleEndian(ReceiveBytes(sizeof(int)));

   Guid ReceiveGuid() => new(ReceiveBytes(GuidByteCount));

   string ReceiveString() => Encoding.UTF8.GetString(ReceiveBytes(ReceiveInt32()));

   byte[] ReceiveBytes(int count)
   {
      var bytes = new byte[count];
      _stream.ReadExactly(bytes);
      return bytes;
   }

   async Task<int> ReceiveInt32Async(CancellationToken cancellationToken) =>
      BinaryPrimitives.ReadInt32LittleEndian(await ReceiveBytesAsync(sizeof(int), cancellationToken).caf());

   async Task<Guid> ReceiveGuidAsync(CancellationToken cancellationToken) =>
      new(await ReceiveBytesAsync(GuidByteCount, cancellationToken).caf());

   async Task<string> ReceiveStringAsync(CancellationToken cancellationToken)
   {
      var byteLength = await ReceiveInt32Async(cancellationToken).caf();
      return Encoding.UTF8.GetString(await ReceiveBytesAsync(byteLength, cancellationToken).caf());
   }

   async Task<byte[]> ReceiveBytesAsync(int count, CancellationToken cancellationToken)
   {
      var bytes = new byte[count];
      await _stream.ReadExactlyAsync(bytes, cancellationToken).caf();
      return bytes;
   }

   sealed class OutboundBuffer
   {
      readonly ArrayBufferWriter<byte> _fields = new();

      internal static OutboundBuffer FromAnnouncements(IReadOnlyCollection<EndpointAnnouncement> announcements)
      {
         var fields = new OutboundBuffer().Int32(announcements.Count);
         foreach(var announcement in announcements)
            fields.Guid(announcement.EndpointId.Value)
                  .String(announcement.Address.Uri.AbsoluteUri);
         return fields;
      }

      OutboundBuffer Int32(int value)
      {
         BinaryPrimitives.WriteInt32LittleEndian(_fields.GetSpan(sizeof(int)), value);
         _fields.Advance(sizeof(int));
         return this;
      }

      OutboundBuffer Guid(Guid value)
      {
         value.TryWriteBytes(_fields.GetSpan(GuidByteCount));
         _fields.Advance(GuidByteCount);
         return this;
      }

      internal OutboundBuffer String(string value)
      {
         var byteLength = Encoding.UTF8.GetByteCount(value);
         Int32(byteLength);
         Encoding.UTF8.GetBytes(value, _fields.GetSpan(byteLength));
         _fields.Advance(byteLength);
         return this;
      }

      internal async Task WriteToAsync(Stream connection, CancellationToken cancellationToken)
      {
         await connection.WriteAsync(_fields.WrittenMemory, cancellationToken).caf();
         await connection.FlushAsync(cancellationToken).caf();
      }

      internal void WriteTo(Stream connection)
      {
         connection.Write(_fields.WrittenSpan);
         connection.Flush();
      }
   }
}
