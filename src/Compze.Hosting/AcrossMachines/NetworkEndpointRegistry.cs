using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Compze.Hosting.AcrossMachines._private;
using Compze.Internals.Logging;
using Compze.Tessaging._internal.Transport;
using Compze.Tessaging._internal.Transport.Tcp;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Threading;
using Compze.Threading.ResourceAccess;
using Compze.Threading.Tasks;

namespace Compze.Hosting.AcrossMachines;

///<summary>A registry through which endpoints on different machines discover each other. It is hosted by an<br/>
/// <see cref="EndpointRegistryServer"/>: processes that open the same name on the same server share it.</summary>
///<remarks>
/// <para>While it is not connected to the server, it lists nothing, and tries to connect every second. So if the<br/>
/// server stops, the endpoints that use the registry lose their connections to each other until it runs again.</para>
/// <para>It can be opened, and endpoints can be announced in it, before the server runs. When it connects, it<br/>
/// announces them to the server.</para>
///</remarks>
public sealed class NetworkEndpointRegistry : IEndpointRegistryAndAnnouncer, IAsyncDisposable
{
   static readonly TimeSpan ReconnectInterval = TimeSpan.FromSeconds(1);

   readonly string _registryName;
   readonly EndPoint _serverAddress;
   readonly IAwaitableThreadShared<Participation> _participation = IAwaitableThreadShared.New(new Participation());
   readonly CancellationTokenSource _disposing = new();
   readonly Task _participationTask;
   readonly IDeduplicatingFailureReporter _connectionFailures;

   ///<summary>Opens the registry named <paramref name="registryName"/> on the server at<br/>
   /// <paramref name="serverAddress"/>: an <see cref="IPEndPoint"/>, or a <see cref="DnsEndPoint"/> if you know<br/>
   /// the host name. Returns at once, and connects in the background.</summary>
   public static NetworkEndpointRegistry Open(string registryName, EndPoint serverAddress) => new(registryName, serverAddress);

   NetworkEndpointRegistry(string registryName, EndPoint serverAddress)
   {
      _registryName = registryName;
      _serverAddress = serverAddress;
      _connectionFailures = IDeduplicatingFailureReporter.New(failure => this.Log().Warning($"The registry '{_registryName}' is not connected to its registry server at {_serverAddress}: {DescribeConnectionFailure(failure)}. It lists no endpoints until it is connected. It tries to connect every {ReconnectInterval.TotalSeconds} s. Consecutive identical failures are logged only once."));
      _participationTask = Task.RunOnDedicatedThreadAsync(ParticipateUntilDisposed);
   }

   ///<summary>The addresses of all endpoints that are announced in the registry. Empty while this process is not<br/>
   /// connected to the server.</summary>
   public IEnumerable<EndpointAddress> ServerEndpointAddresses => _participation.Read(it => it.Membership.ToList());

   ///<summary>Blocks until the listed addresses have changed, <paramref name="timeout"/> has passed, or<br/>
   /// <paramref name="cancellationToken"/> is cancelled.</summary>
   public void AwaitPossibleMembershipChange(TimeSpan timeout, CancellationToken cancellationToken)
   {
      var initialMembership = _participation.Read(it => it.Membership.ToHashSet());
      try
      {
         _participation.TryAwait(it => !it.Membership.SetEquals(initialMembership), cancellationToken, new WaitTimeout(timeout));
      }
      catch(OperationCanceledException) //The caller cancels the token when it stops reconciling. That is one of this method's three reasons to return, not a failure.
      {
      }
   }

   ///<summary>Announces that the endpoint listens at <paramref name="address"/>. Replaces the address that this<br/>
   /// process announced for the endpoint before. Returns at once, and notifies the server in the background.</summary>
   public void AnnounceEndpointAddress(EndpointId endpointId, EndpointAddress address) => _participation.Update(it => it.Announce(endpointId, address));

   ///<summary>Retracts <paramref name="address"/>, which this process has announced for the endpoint. Does nothing<br/>
   /// if this process has announced another address for the endpoint since. Returns at once, and notifies the<br/>
   /// server in the background.</summary>
   public void RetractEndpointAddress(EndpointId endpointId, EndpointAddress address) => _participation.Update(it => it.Retract(endpointId, address));

   ///<summary>Closes the connection to the server, which removes the addresses that this process has announced.</summary>
   public async ValueTask DisposeAsync()
   {
      if(_disposing.IsCancellationRequested) return;
      await _disposing.CancelAsync().caf(); //Closes the connection, or the socket that is still connecting, because the registry's threads may be blocked on either.
      await _participationTask.caf();
      _disposing.Dispose();
   }

   void ParticipateUntilDisposed()
   {
      while(!_disposing.IsCancellationRequested)
      {
         try
         {
            RunConnection();
         }
         catch(OperationCanceledException) when(_disposing.IsCancellationRequested) //This registry is being disposed.
         {
            return;
         }
         catch(ObjectDisposedException) when(_disposing.IsCancellationRequested) //Disposing this registry closed the connection during a send or a receive.
         {
            return;
         }
         catch(SocketException exception) //Nothing listens at the address, or the network has no route to it.
         {
            ReportConnectionFailure(exception);
         }
         catch(IOException exception) //The server stopped, its process ended, or its machine disappeared from the network and the operating system dropped the connection.
         {
            ReportConnectionFailure(exception);
         }
         catch(TimeoutException exception) //The server did not respond before the connection timeout.
         {
            ReportConnectionFailure(exception);
         }

         _disposing.Token.WaitHandle.WaitOne(ReconnectInterval);
      }
   }

   void RunConnection()
   {
      using var connection = new RegistryConnection(ConnectToServer());
      using var closeOnDisposal = _disposing.Token.Register(connection.Dispose); //Cancels a blocking read or write that is in progress.
      try
      {
         connection.SendRegistryName(_registryName);
         ReportConnectionEstablished();
         connection.RunDuplex(sending: cancellationToken => SendAnnouncementUpdates(connection, cancellationToken),
                                                     receiving: cancellationToken => ReceiveMembership(connection, cancellationToken),
                                                     _disposing.Token);
      }
      finally
      {
         _participation.Update(it => it.ClearMembership());
      }
   }

   Stream ConnectToServer() =>
      TcpConnection.CreateNetworkStream(TcpConnection.Connect(_serverAddress, VanishedMachineDetection.ConnectionTimeout, _disposing.Token));

   void SendAnnouncementUpdates(RegistryConnection connection, CancellationToken cancellationToken)
   {
      long? lastSentVersion = null;
      while(!cancellationToken.IsCancellationRequested)
         lastSentVersion = SendNextAnnouncementVersion(lastSentVersion, connection, cancellationToken);
   }

   long SendNextAnnouncementVersion(long? lastSentVersion, RegistryConnection connection, CancellationToken cancellationToken)
   {
      var (announcements, version) = _participation.ReadWhen(it => it.AnnouncementsVersion != lastSentVersion,
                                                             it => (it.Announcements, it.AnnouncementsVersion),
                                                             cancellationToken);
      connection.SendAnnouncements(announcements);
      return version;
   }

   void ReceiveMembership(RegistryConnection connection, CancellationToken cancellationToken)
   {
      while(!cancellationToken.IsCancellationRequested)
      {
         var membership = connection.ReceiveAnnouncements();
         _participation.Update(it => it.UpdateMembership(membership));
      }
   }

   void ReportConnectionFailure(Exception failure)
   {
      if(_disposing.IsCancellationRequested) return;
      _connectionFailures.Report(failure);
   }

   static string DescribeConnectionFailure(Exception failure) => failure switch
   {
      SocketException => $"no connection could be made: {failure.Message}",
      IOException => $"the connection ended: {failure.Message}",
      TimeoutException => $"the server did not respond to a connection attempt within {VanishedMachineDetection.ConnectionTimeout.TotalSeconds:0} seconds",
      _ => throw new UnreachableException($"Unexpected registry connection failure of type {failure.GetType()}.")
   };

   void ReportConnectionEstablished()
   {
      _connectionFailures.ReportSuccess();
      this.Log().Info($"The registry '{_registryName}' is connected to its registry server at {_serverAddress}.");
   }

   sealed class Participation
   {
      readonly Dictionary<EndpointId, EndpointAddress> _announcedAddressByEndpoint = new();

      internal long AnnouncementsVersion { get; private set; }

      internal IReadOnlyList<EndpointAnnouncement> Announcements => [.._announcedAddressByEndpoint.Select(it => new EndpointAnnouncement(it.Key, it.Value))];

      internal HashSet<EndpointAddress> Membership { get; private set; } = [];

      internal void Announce(EndpointId endpointId, EndpointAddress address)
      {
         _announcedAddressByEndpoint[endpointId] = address;
         AnnouncementsVersion++;
      }

      internal void Retract(EndpointId endpointId, EndpointAddress address)
      {
         if(!IsAnnouncedAt(endpointId, address)) return;
         _announcedAddressByEndpoint.Remove(endpointId);
         AnnouncementsVersion++;
      }

      bool IsAnnouncedAt(EndpointId endpointId, EndpointAddress address) =>
         _announcedAddressByEndpoint.TryGetValue(endpointId, out var announcedAddress) && announcedAddress == address;

      internal void UpdateMembership(IReadOnlyList<EndpointAnnouncement> announcements) => Membership = [..announcements.Select(it => it.Address)];

      internal void ClearMembership() => Membership = [];
   }
}
