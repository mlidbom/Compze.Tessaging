using Compze.Internals.Logging;
using Compze.Tessaging._internal.Transport;
using Compze.Threading.Tasks;
using Compze.Threading.ResourceAccess;

namespace Compze.Hosting.AcrossMachines._private;

sealed class RegistryParticipant : IAsyncDisposable
{
   readonly RegistryConnection _connection;
   readonly IAwaitableThreadShared<NamedRegistries> _registries;

   internal RegistryParticipant(Stream connection, IAwaitableThreadShared<NamedRegistries> registries)
   {
      _connection = new RegistryConnection(new ServerConnectionStream(connection));
      _registries = registries;
   }

   public ValueTask DisposeAsync() => _connection.DisposeAsync();

   internal async Task ServeConnectionAsync(CancellationToken serverStopping)
   {
      NamedRegistry? registry = null;
      try
      {
         var registryName = await _connection.ReceiveRegistryNameAsync(serverStopping).caf();
         registry = _registries.Update(registries => registries.GetOrAdd(registryName));
         await RegistryConnection.RunDuplexAsync(sending: cancellationToken => SendMembershipUpdatesAsync(registry, cancellationToken),
                                                                         receiving: cancellationToken => ReceiveAnnouncementsAsync(registry, cancellationToken),
                                                                         serverStopping).caf();
      }
      catch(IOException exception) //The connection ended, which is how a participant leaves: its registry was disposed or its process ended, and the connection closed with it, or its machine vanished and the operating system gave the connection up.
      {
         if(!ConnectionErrors.IsDisconnect(exception)) this.Log().Warning(exception, "The connection to a participant of the registry failed with an error that is not a normal disconnect, and has been closed. The registry does not list the participant's endpoints until the participant has connected again.");
      }
      catch(OperationCanceledException) when(serverStopping.IsCancellationRequested) //The server stops, and its participants with it.
      {
      }
      finally
      {
         if(registry != null) _registries.Update(_ => registry.RemoveParticipantAnnouncements(this));
      }
   }

   async Task ReceiveAnnouncementsAsync(NamedRegistry registry, CancellationToken cancellationToken)
   {
      while(!cancellationToken.IsCancellationRequested)
      {
         var announcements = await _connection.ReceiveAnnouncementsAsync(cancellationToken).caf();
         _registries.Update(_ => registry.ReplaceParticipantAnnouncements(this, announcements));
      }
   }

   async Task SendMembershipUpdatesAsync(NamedRegistry registry, CancellationToken cancellationToken)
   {
      long? lastSentVersion = null;
      while(!cancellationToken.IsCancellationRequested)
         lastSentVersion = await SendNextMembershipVersionAsync(lastSentVersion, registry, cancellationToken).caf();
   }

   async Task<long> SendNextMembershipVersionAsync(long? lastSentVersion, NamedRegistry registry, CancellationToken cancellationToken)
   {
      var (membership, version) = await _registries.ReadWhenAsync(_ => registry.MembershipVersion != lastSentVersion,
                                                                  _ => (registry.Membership, registry.MembershipVersion),
                                                                  cancellationToken).caf();
      await _connection.SendAnnouncementsAsync(membership, cancellationToken).caf();
      return version;
   }
}
