using System.Text;
using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.Endpoints.Discovery._internal;
using Compze.Internals.SystemBX.DiagnosticsBX;
using Compze.Internals.SystemBX.IOBX;
using Compze.Threading.Interprocess.ResourceAccess;
using Compze.Threading;
using Compze.Threading.Tasks;

namespace Compze.Hosting.SameMachine;

///<summary>A registry through which the endpoints of several processes on one machine discover each other. The<br/>
/// processes share it by opening the same name in the same directory. It needs no server.</summary>
///<remarks>
/// <para>The registry is stored in a file. An address is listed only while the process that announced it runs, so<br/>
/// the addresses of a crashed process disappear.</para>
/// <para>Processes discover each other only if their versions of Compze store the registry in the same format.<br/>
/// Endpoints that cannot discover each other during an upgrade do so again once both are upgraded, and<br/>
/// exactly-once tessages are then delivered.</para>
///</remarks>
public class InterprocessEndpointRegistry : IEndpointRegistryAndAnnouncer, ICancellableEndpointRegistry, IHandoverAwareEndpointAddressAnnouncer, IDisposable
{
   const string FormatVersion = "v3";
   const int MaxRegistryBytes = 64 * 1024;
   const string RegistryFilesFolderName = "InterprocessEndpointRegistry"; //Not nameof so that code refactoring does not break storage
   readonly IInterprocessObject<RegistryState> _sharedState;
   readonly TimeProvider _clock;
   DateTime UtcNow => _clock.GetUtcNow().UtcDateTime;

   ///<summary>Opens the registry named <paramref name="registryName"/> in <paramref name="directory"/>, and<br/>
   /// creates it if it does not exist.</summary>
   ///<param name="registryName">A valid file name, without <c>/</c> or <c>\</c>. Processes whose endpoints should<br/>
   /// not discover each other must use different names or directories.</param>
   ///<param name="directory">The directory of the registry's file.</param>
   public static InterprocessEndpointRegistry OpenOrCreate(string registryName, DirectoryInfo directory) =>
      OpenOrCreate(registryName, directory, TimeProvider.System);

   ///<summary>Opens the registry with a clock of its own, such as a fake clock in a test.</summary>
   ///<param name="registryName">A valid file name, without <c>/</c> or <c>\</c>.</param>
   ///<param name="directory">The directory of the registry's file.</param>
   ///<param name="clock">Times the waits, and how long a successor may take to announce itself<br/>
   /// (<see cref="IEndpoint.HandOverToSuccessorAsync"/>). All processes that open the registry must have the same<br/>
   /// time, so a test with a fake clock must use a directory of its own.</param>
   public static InterprocessEndpointRegistry OpenOrCreate(string registryName, DirectoryInfo directory, TimeProvider clock) =>
      new(registryName, directory, clock);

   InterprocessEndpointRegistry(string registryName, DirectoryInfo directory, TimeProvider clock)
   {
      Argument.NotNull(clock);
      _clock = clock;
      Argument.Assert(IsPortableFileName(registryName), $@"'{registryName}' is not a valid registry name. The name becomes part of a file name, so it must be a valid file name that contains neither '/' nor '\'.");
      _sharedState = IInterprocessObject.NewGlobal(directory.CreateSubdirectory(RegistryFilesFolderName).File($"{registryName}_{FormatVersion}_f{IInterprocessObject.FileFormatVersion}.mmf"),
                                                   new RegistryState.Serializer(),
                                                   createDefault: () => new RegistryState(),
                                                   MaxRegistryBytes,
                                                   clock);

      static bool IsPortableFileName(string name) => !string.IsNullOrWhiteSpace(name) && name.IndexOfAny([..Path.GetInvalidFileNameChars(), '\\', '/']) < 0;
   }

   ///<summary>The addresses of the announced endpoints whose processes are still running.</summary>
   public IEnumerable<EndpointAddress> ServerEndpointAddresses => ReadServerEndpointAddresses(CancellationToken.None);

   IEnumerable<EndpointAddress> ICancellableEndpointRegistry.ReadServerEndpointAddresses(CancellationToken cancellationToken) => ReadServerEndpointAddresses(cancellationToken);

   IEnumerable<EndpointAddress> ReadServerEndpointAddresses(CancellationToken cancellationToken) =>
      _sharedState.Read(state => state.LiveAddresses.DistinctBy(address => address.Uri.AbsoluteUri).ToList(), cancellationToken);

   ///<summary>Blocks until the listed addresses have changed, <paramref name="timeout"/> has passed, or<br/>
   /// <paramref name="cancellationToken"/> is cancelled.</summary>
   ///<remarks>It returns as soon as an endpoint is announced or retracted, in any process. A crash of an<br/>
   /// endpoint's process does not end the wait.</remarks>
   public void AwaitPossibleMembershipChange(TimeSpan timeout, CancellationToken cancellationToken)
   {
      try
      {
         var initialMembership = _sharedState.Read(GetLiveAddressUris, cancellationToken);
         _sharedState.TryAwait(state => !GetLiveAddressUris(state).SetEquals(initialMembership), cancellationToken, new WaitTimeout(timeout));
      }
      catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) //The caller cancels the token when it stops reconciling. That is one of this method's three reasons to return, not a failure.
      {
      }
   }

   static HashSet<string> GetLiveAddressUris(RegistryState state) =>
      [..state.LiveAddresses.Select(address => address.Uri.AbsoluteUri)];

   ///<summary>Announces that the endpoint listens at <paramref name="address"/>, in this process. Replaces the<br/>
   /// address announced for the endpoint before.</summary>
   public void AnnounceEndpointAddress(EndpointId endpointId, EndpointAddress address) => AnnounceEndpointAddress(endpointId, address, ProcessIdentity.Current);

   ///<summary>Announces that the endpoint listens at <paramref name="address"/>, in<br/>
   /// <paramref name="announcingProcess"/>. Replaces the address announced for the endpoint before.</summary>
   public void AnnounceEndpointAddress(EndpointId endpointId, EndpointAddress address, ProcessIdentity announcingProcess) =>
      _sharedState.Update(state => state.Announce(endpointId.Value, address, announcingProcess, UtcNow));

   ///<summary>Retracts <paramref name="address"/>, which this process has announced for the endpoint. Does nothing<br/>
   /// if another address has been announced for the endpoint since.</summary>
   public void RetractEndpointAddress(EndpointId endpointId, EndpointAddress address) => RetractEndpointAddress(endpointId, address, ProcessIdentity.Current);

   ///<summary>Retracts <paramref name="address"/>, which <paramref name="announcingProcess"/> has announced for<br/>
   /// the endpoint. Does nothing if another address has been announced for the endpoint since.</summary>
   public void RetractEndpointAddress(EndpointId endpointId, EndpointAddress address, ProcessIdentity announcingProcess) =>
      _sharedState.Update(state => state.Retract(endpointId.Value, address, announcingProcess));

   void IHandoverAwareEndpointAddressAnnouncer.RetractEndpointAddressForSuccessor(EndpointId endpointId, EndpointAddress address, TimeSpan successorAnnouncementTimeout)
   {
      var now = UtcNow;
      var successorAnnouncementDeadline = DateTime.MaxValue - now > successorAnnouncementTimeout ? now + successorAnnouncementTimeout : DateTime.MaxValue;
      _sharedState.Update(state => state.RetractForSuccessor(endpointId.Value, address, ProcessIdentity.Current, successorAnnouncementDeadline, now));
   }

   ///<summary>Returns the address of <paramref name="endpoint"/>, or null if it is not running. Use it in a<br/>
   /// program that needs to know whether the endpoint runs, such as one that starts it if it does not.</summary>
   ///<remarks>
   /// <para>If the endpoint is being handed over to a new instance<br/>
   /// (<see cref="IEndpoint.HandOverToSuccessorAsync"/>), it waits for the new instance to announce itself, and<br/>
   /// returns its address. If that takes longer than the time allowed for the handover, it returns null.</para>
   /// <para>To call the endpoint, you do not need its address: use a<br/>
   /// <see cref="Compze.Tessaging.Typermedia.Client.TypermediaClient"/> with this registry.</para>
   ///</remarks>
   ///<param name="endpoint">The id of the endpoint.</param>
   ///<param name="cancellationToken">Cancels the wait for a new instance.</param>
   ///<exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled during the<br/>
   /// wait.</exception>
   public async Task<EndpointAddress?> GetAddressAsync(EndpointId endpoint, CancellationToken cancellationToken = default)
   {
      while(true)
      {
         var (address, handoverDeadline) = _sharedState.Read(state => (state.FindLiveAddress(endpoint.Value), state.FindHandoverDeadline(endpoint.Value)), cancellationToken);
         if(address != null) return address;
         if(handoverDeadline - UtcNow is not {} remainingHandoverTime || remainingHandoverTime <= TimeSpan.Zero) return null;
         await _sharedState.TryAwaitAsync(CanResumeLookup, cancellationToken, new WaitTimeout(remainingHandoverTime)).caf();

         bool CanResumeLookup(RegistryState state) =>
            state.FindLiveAddress(endpoint.Value) != null || state.FindHandoverDeadline(endpoint.Value) != handoverDeadline || UtcNow >= handoverDeadline;
      }
   }

   ///<summary>Deletes the registry's file, for all processes that share the registry.</summary>
   public void Delete() => _sharedState.Delete();

   ///<summary>Closes the registry in this process. Its file remains: see <see cref="Delete"/>.</summary>
   public void Dispose() => _sharedState.Dispose();

   class RegistryState
   {
      readonly List<Announcement> _announcements = [];
      readonly List<Handover> _handovers = [];

      internal IEnumerable<EndpointAddress> LiveAddresses => _announcements.Where(it => it.AnnouncingProcess.IsCurrentlyRunning).Select(it => it.Address);

      internal EndpointAddress? FindLiveAddress(Guid endpointId) =>
         _announcements.FirstOrDefault(it => it.EndpointId == endpointId && it.AnnouncingProcess.IsCurrentlyRunning)?.Address;

      internal DateTime? FindHandoverDeadline(Guid endpointId) => _handovers.FirstOrDefault(it => it.EndpointId == endpointId)?.SuccessorAnnouncementDeadline;

      internal void Announce(Guid endpointId, EndpointAddress address, ProcessIdentity announcingProcess, DateTime now)
      {
         _announcements.RemoveAll(it => it.EndpointId == endpointId || !it.AnnouncingProcess.IsCurrentlyRunning);
         _handovers.RemoveAll(it => it.EndpointId == endpointId || it.IsExpired(now));
         _announcements.Add(new Announcement(endpointId, address, announcingProcess));
      }

      internal bool Retract(Guid endpointId, EndpointAddress address, ProcessIdentity announcingProcess) =>
         _announcements.RemoveAll(it => it.EndpointId == endpointId && it.Address == address && it.AnnouncingProcess == announcingProcess) > 0;

      internal void RetractForSuccessor(Guid endpointId, EndpointAddress address, ProcessIdentity announcingProcess, DateTime successorAnnouncementDeadline, DateTime now)
      {
         if(!Retract(endpointId, address, announcingProcess)) return;
         _handovers.RemoveAll(it => it.EndpointId == endpointId || it.IsExpired(now));
         _handovers.Add(new Handover(endpointId, successorAnnouncementDeadline));
      }

      class Announcement(Guid endpointId, EndpointAddress address, ProcessIdentity announcingProcess)
      {
         internal Guid EndpointId { get; } = endpointId;
         internal EndpointAddress Address { get; } = address;
         internal ProcessIdentity AnnouncingProcess { get; } = announcingProcess;
      }

      class Handover(Guid endpointId, DateTime successorAnnouncementDeadline)
      {
         internal Guid EndpointId { get; } = endpointId;
         internal DateTime SuccessorAnnouncementDeadline { get; } = successorAnnouncementDeadline;
         internal bool IsExpired(DateTime now) => SuccessorAnnouncementDeadline <= now;
      }

      internal class Serializer : IInterprocessObjectSerializer<RegistryState>
      {
         public byte[] Serialize(RegistryState instance)
         {
            using var buffer = new MemoryStream();
            using var writer = new BinaryWriter(buffer, Encoding.UTF8);
            writer.Write(instance._announcements.Count);
            foreach(var announcement in instance._announcements)
            {
               writer.Write(announcement.EndpointId.ToByteArray());
               writer.Write(announcement.Address.Uri.AbsoluteUri);
               writer.Write(announcement.AnnouncingProcess.ProcessId);
               writer.Write(announcement.AnnouncingProcess.StartTime.Ticks);
            }

            writer.Write(instance._handovers.Count);
            foreach(var handover in instance._handovers)
            {
               writer.Write(handover.EndpointId.ToByteArray());
               writer.Write(handover.SuccessorAnnouncementDeadline.Ticks);
            }

            writer.Flush();
            return buffer.ToArray();
         }

         public RegistryState Deserialize(byte[] data)
         {
            using var buffer = new MemoryStream(data);
            using var reader = new BinaryReader(buffer, Encoding.UTF8);
            var state = new RegistryState();
            var announcementCount = ReadCount(reader, "announcements");
            for(var index = 0; index < announcementCount; index++)
            {
               state._announcements.Add(new Announcement(endpointId: new Guid(reader.ReadBytes(16)),
                                                          address: new EndpointAddress(new Uri(reader.ReadString(), UriKind.Absolute)),
                                                          announcingProcess: new ProcessIdentity(reader.ReadInt32(), new DateTime(reader.ReadInt64(), DateTimeKind.Utc))));
            }

            var handoverCount = ReadCount(reader, "handovers");
            for(var index = 0; index < handoverCount; index++)
               state._handovers.Add(new Handover(endpointId: new Guid(reader.ReadBytes(16)), successorAnnouncementDeadline: new DateTime(reader.ReadInt64(), DateTimeKind.Utc)));

            if(buffer.Position != buffer.Length) throw new InvalidDataException("The registry has data after its last handover.");
            return state;
         }

         static int ReadCount(BinaryReader reader, string itemDescription)
         {
            var count = reader.ReadInt32();
            if(count < 0) throw new InvalidDataException($"The registry declares a negative number of {itemDescription} ({count}).");
            return count;
         }
      }
   }
}
