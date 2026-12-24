using Compze.Internals.Contracts;
using Compze.Internals.Logging;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._internal.Transport;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Threading;

namespace Compze.Tessaging._private.Transport.FramedConnections;

///<summary>Serves the duplex connections the transport's <see cref="IConnectionListener"/> accepts, and groups them by<br/>
/// client instance. A reconnect shares the same execution window as work on the old connection until that work<br/>
/// actually ends, and supersedes the old connection when the server still holds it.</summary>
///<remarks>Each connection is served by a task of the endpoint's <see cref="ITaskRunner"/>, so a failure that ends serving it,<br/>
/// other than the stop, the connection's own end (<see cref="ConnectionErrors"/>) and a malformed frame, is the endpoint's fatal<br/>
/// failure (<see cref="FatalFailures"/>): the endpoint stops on it, rather than go on with the failure seen by no one. The<br/>
/// server's own close of a connection is one of its ends, and the stop's cancellation of a read or a write is the stop, whatever<br/>
/// exception either makes the read or the write fail with (<see cref="ServerConnectionStream"/>).</remarks>
///<remarks>As it stops, the server tells each client so, and waits for the clients to close their connections, which each does once it has every<br/>
/// reply. It closes a connection itself only when that takes longer than <see cref="ClientCloseTimeout"/>: over TCP, closing a connection that<br/>
/// holds something unread can discard replies that the client hasn't read yet, and the client can't know whether what it sent was read. See<br/>
/// <c>src/Compze.Tessaging/dev_docs/how-an-endpoint-stops-serving-its-callers.md</c>.</remarks>
sealed class FramedConnectionServer : IAsyncDisposable
{
   ///<summary>How long the server waits for its clients to close their connections, once it has replied to all it executed. Only a client that hangs, or<br/>
   /// can't be reached, takes this long.</summary>
   static readonly TimeSpan ClientCloseTimeout = TimeSpan.FromSeconds(5);

   readonly IConnectionListener _listener;
   readonly TransportRequestHandlerMap _handlers;
   readonly ITaskRunner _taskRunner;
   readonly Dictionary<Guid, ServerPeer> _peers = new();
   ///<summary>Cancelled when the server accepts no more connections.</summary>
   readonly CancellationTokenSource _stopAccepting = new();
   ///<summary>Cancelled when the server no longer waits for its clients to close their connections.</summary>
   readonly CancellationTokenSource _stopWaitingForClients = new();
   readonly IMonitor _monitor = IMonitor.New();
   ///<summary>The tasks that serve the connections.</summary>
   readonly HashSet<Task> _connections = [];
   bool _listening;

   public FramedConnectionServer(IConnectionListener listener, TransportRequestHandlerMap handlers, ITaskRunner taskRunner)
   {
      _listener = listener;
      _handlers = handlers;
      _taskRunner = taskRunner;
   }

   ///<summary>The address clients connect to. Read it once <see cref="StartAsync"/> has run: a transport whose address is<br/>
   /// decided when it starts listening has none before.</summary>
   public EndpointAddress Address => _listener.Address;

   public Task StartAsync()
   {
      State.Assert(!_listening);
      _listener.StartListening(StartConnectionHandler);
      _listening = true;
      this.Log().Info($"Transport server listening at {Address.Uri}");
      return Task.CompletedTask;
   }

   ///<summary>Stops accepting connections, and ends when the clients have closed those it serves. A stop runs once, also when it fails:<br/>
   /// a later stop, such as disposal's, does nothing, so it never touches the <see cref="TransportRequestHandlerMap"/> the<br/>
   /// endpoint's container may have disposed by then.</summary>
   public async Task StopAsync()
   {
      if(!_listening) return;
      _listening = false;
      _handlers.CloseRemoteAdmission();
      await _handlers.AwaitRemoteExecutionsAsync().caf();
      //Before waiting for the connections to end, so that no new one can keep the wait going.
      try { await _listener.StopListeningAsync().caf(); }
      finally
      {
         await _stopAccepting.CancelAsync().caf();
         await EndConnectionsAsync().caf();
      }

      this.Log().Info($"Transport server at {Address.Uri} stopped");
   }

   ///<summary>Waits until the clients have closed their connections, and closes those still open after <see cref="ClientCloseTimeout"/>.</summary>
   async Task EndConnectionsAsync()
   {
      var connections = _monitor.Locked(() => _connections.ToArray());
      var allEnded = Task.WhenAll(connections);
      await allEnded.WaitAsync(ClientCloseTimeout, _handlers.Clock).caf(ConfigureAwaitOptions.SuppressThrowing);
      if(connections.Count(it => !it.IsCompleted) is var open and not 0)
         this.Log().Warning($"The transport server at {Address.Uri} closes {open} connection(s) that the client had not closed {ClientCloseTimeout.TotalSeconds:0} seconds after the server had finished all it executed. Such a client does not know the outcome of a call whose reply it has not read.");

      await _stopWaitingForClients.CancelAsync().caf();
      await allEnded.caf();
   }

   public async ValueTask DisposeAsync()
   {
      await StopAsync().caf();
      await _listener.DisposeAsync().caf();
      _stopAccepting.Dispose();
      _stopWaitingForClients.Dispose();
   }

   void StartConnectionHandler(Stream accepted)
   {
      var serving = _taskRunner.RunAsync($"Serving a connection at {Address.Uri}", () => ServeAndDisposeConnectionAsync(accepted));
      _monitor.Locked(() => _connections.Add(serving));
      _ = RemoveOnceEndedAsync(serving);
   }

   async Task RemoveOnceEndedAsync(Task serving)
   {
      await serving.caf();
      _monitor.Locked(() => _connections.Remove(serving));
   }

   async Task ServeAndDisposeConnectionAsync(Stream accepted)
   {
      var connection = new ServerConnectionStream(accepted);
      try { await ServeConnectionAsync(connection).caf(); }
      finally { await connection.DisposeAsync().caf(); }
   }

   async Task ServeConnectionAsync(ServerConnectionStream connection)
   {
      try
      {
         using var abort = _handlers.ForcedStop.Register(connection.Dispose);
         var token = _stopAccepting.Token;
         var clientProtocolVersion = await ExchangeFraming.ReadPeerProtocolVersionAsync(connection, token).caf();
         if(clientProtocolVersion != ExchangeFraming.Version)
         {
            await RejectIncompatibleClientAsync(clientProtocolVersion, connection, token).caf();
            return;
         }
         var introduction = await ExchangeFraming.ReadClientIntroductionAsync(connection, token).caf();
         var peer = _monitor.Locked(() =>
         {
            if(!_peers.TryGetValue(introduction.ClientInstanceId, out var known)) _peers.Add(introduction.ClientInstanceId, known = new ServerPeer());
            known.Connections++;
            return known;
         });
         try
         {
            await ServerConnection.ServeAsync(connection, peer, introduction.ConnectionNumber, _handlers, stopAccepting: token, _stopWaitingForClients.Token).caf();
         }
         finally
         {
            _monitor.Locked(() =>
            {
               if(--peer.Connections != 0) return;
               _peers.Remove(introduction.ClientInstanceId);
               peer.Dispose();
            });
         }
      }
      catch(Exception malformed) when(malformed is InvalidDataException or FormatException or ArgumentOutOfRangeException or System.Text.DecoderFallbackException)
      {
         this.Log().Warning(malformed, "Closed a connection with an invalid protocol frame.");
      }
      catch(OperationCanceledException) when(_stopAccepting.IsCancellationRequested) {} //The stop ended the negotiation, or no longer waits for the client to close the connection.
      catch(IOException ended) when(ConnectionErrors.IsDisconnect(ended)) {} //The server closed the connection, or the client closed its end or vanished mid-conversation. The client side is the one that observes and handles the failure.
   }

   ///<summary>Logs the protocol version mismatch and sends the endpoint's version to the client.</summary>
   async Task RejectIncompatibleClientAsync(byte clientProtocolVersion, Stream connection, CancellationToken token)
   {
      this.Log().Warning($"Rejected the connection of a client that speaks version {clientProtocolVersion} of Compze's transport protocol: the endpoint listening at {Address.Uri} speaks version {ExchangeFraming.Version}. {ProtocolVersionDifference.GetUpgradeGuidance(localProtocolVersion: ExchangeFraming.Version, peerProtocolVersion: clientProtocolVersion, peerProcessDescription: "the client's process")}");
      await ExchangeFraming.RejectIncompatibleClientAsync(connection, token).caf();
   }
}
