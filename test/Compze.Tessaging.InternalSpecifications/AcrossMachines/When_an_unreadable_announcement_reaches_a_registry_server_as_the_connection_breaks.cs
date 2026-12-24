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

///<summary>A registry server that can't read what a participant announced fails to serve that participant, and its owner is to learn why. Here<br/>
/// the connection breaks at the same moment under the server's send of the registry's membership. The end of a connection is how<br/>
/// participants leave, and no failure, but it must not hide the failure.</summary>
///<remarks>A send that the server cancels because of the failure ends too, and on Windows it can end as on a broken connection. Whether that<br/>
/// came first was a race, which no specification can decide. A connection that has already broken comes first every time.</remarks>
public class When_an_unreadable_announcement_reaches_a_registry_server_as_the_connection_breaks : UniversalTestBase
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(15);

   readonly RegistryParticipant _participant = new(new BrokenConnection(), IAwaitableThreadShared.New(new NamedRegistries()));
   Exception? _failure;

   protected override async Task InitializeAsyncInternal()
   {
      var serving = _participant.ServeConnectionAsync(CancellationToken.None);
      await serving.WaitAsync(TestTimeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
      _failure = serving.Exception?.InnerException;
   }

   protected override async Task DisposeAsyncInternal() => await _participant.DisposeAsync();

   [XF] public void serving_the_participant_fails_with_what_reading_the_announcement_failed_with() => (_failure is UriFormatException).Must().BeTrue();

   ///<summary>The server's end of the connection to the participant: what the participant sent can still be read, a registry's name and then<br/>
   /// the announcement of an endpoint at something that is no address, and every write fails.</summary>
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
