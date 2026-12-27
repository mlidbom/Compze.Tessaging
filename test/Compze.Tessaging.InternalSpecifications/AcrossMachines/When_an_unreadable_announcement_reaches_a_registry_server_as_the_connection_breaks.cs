using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Compze.Hosting.AcrossMachines._private;
using Compze.Must;
using Compze.Tests.Infrastructure;
using Compze.Threading.ResourceAccess;
using Compze.xUnitBDD;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications.AcrossMachines;

public class When_an_unreadable_announcement_reaches_a_registry_server_as_the_connection_breaks : UniversalTestBase
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(15);

   readonly RegistryParticipant _participant = new(new BrokenConnection(), IAwaitableThreadShared.New(new NamedRegistries()));
   Exception? _failure;

   protected override async Task InitializeAsyncInternal()
   {
      var serveTask = _participant.ServeConnectionAsync(CancellationToken.None);
      await serveTask.WaitAsync(TestTimeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
      _failure = serveTask.Exception?.InnerException;
   }

   protected override async Task DisposeAsyncInternal() => await _participant.DisposeAsync();

   [XF] public void serving_the_participant_fails_with_what_reading_the_announcement_failed_with() => (_failure is UriFormatException).Must().BeTrue();

   sealed class BrokenConnection() : MemoryStream([..EncodeString("registry"), ..EncodeInt32(1), ..Guid.NewGuid().ToByteArray(), ..EncodeString("no address")])
   {
      public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
         ValueTask.FromException(new IOException("Unable to transfer data on the transport connection.", new SocketException((int)SocketError.ConnectionReset)));

      static byte[] EncodeInt32(int value)
      {
         var encoded = new byte[sizeof(int)];
         BinaryPrimitives.WriteInt32LittleEndian(encoded, value);
         return encoded;
      }

      static byte[] EncodeString(string value) => [..EncodeInt32(Encoding.UTF8.GetByteCount(value)), ..Encoding.UTF8.GetBytes(value)];
   }
}
