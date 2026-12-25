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

   internal async Task ServeConnectionAsync(CancellationToken serverStops)
   {
      NamedRegistry? registry = null;
      try
      {
         var registryName = await _connection.ReceiveRegistryNameAsync(serverStops).caf();
         registry = _registries.Update(registries => registries.GetOrAdd(registryName));
         await RegistryConnection.RunDuplexAsync(sending: connectionEnds => SendMembershipUpdatesAsync(registry, connectionEnds),
                                                                         receiving: connectionEnds => ReceiveAnnouncementsAsync(registry, connectionEnds),
                                                                         serverStops).caf();
      }
      catch(IOException ended) //The connection ended, which is how a participant leaves: its registry was disposed or its process ended, and the connection closed with it, or its machine vanished and the operating system gave the connection up.
      {
         if(!ConnectionErrors.IsDisconnect(ended)) this.Log().Warning(ended, "The connection to a participant of a registry failed, although neither end closed it, and is closed. The participant is out of the registry until it has connected again.");
      }
      catch(OperationCanceledException) when(serverStops.IsCancellationRequested) //The server stops, and its participants with it.
      {
      }
      finally
      {
         if(registry != null) _registries.Update(_ => registry.RemoveParticipantAnnouncements(this));
      }
   }

   async Task ReceiveAnnouncementsAsync(NamedRegistry registry, CancellationToken connectionEnds)
   {
      while(!connectionEnds.IsCancellationRequested)
      {
         var announcements = await _connection.ReceiveAnnouncementsAsync(connectionEnds).caf();
         _registries.Update(_ => registry.ReplaceParticipantAnnouncements(this, announcements));
      }
   }

   async Task SendMembershipUpdatesAsync(NamedRegistry registry, CancellationToken connectionEnds)
   {
      long? versionSent = null;
      while(!connectionEnds.IsCancellationRequested)
         versionSent = await SendNextMembershipVersionAsync(versionSent, registry, connectionEnds).caf();
   }

   async Task<long> SendNextMembershipVersionAsync(long? versionSent, NamedRegistry registry, CancellationToken connectionEnds)
   {
      var (membership, version) = await _registries.ReadWhenAsync(_ => registry.MembershipVersion != versionSent,
                                                                  _ => (registry.Membership, registry.MembershipVersion),
                                                                  connectionEnds).caf();
      await _connection.SendAnnouncementsAsync(membership, connectionEnds).caf();
      return version;
   }
}
