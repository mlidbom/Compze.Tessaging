using Compze.Internals.Contracts;
using Compze.Internals.Logging;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._internal.Transport;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Threading;

namespace Compze.Tessaging._private.Transport.FramedConnections;

sealed class FramedConnectionServer : IAsyncDisposable
{
   static readonly TimeSpan ClientCloseTimeout = TimeSpan.FromSeconds(5);

   readonly EndpointInstance _instance;
   readonly IConnectionListener _listener;
   readonly TransportRequestHandlerMap _handlers;
   readonly ITaskRunner _taskRunner;
   readonly Dictionary<Guid, ServerPeer> _peers = new();
   readonly CancellationTokenSource _stopAccepting = new();
   readonly CancellationTokenSource _clientCloseWaitCancellation = new();
   readonly IMonitor _monitor = IMonitor.New();
   readonly HashSet<Task> _connections = [];
   bool _listening;

   public FramedConnectionServer(EndpointInstance instance, IConnectionListener listener, TransportRequestHandlerMap handlers, ITaskRunner taskRunner)
   {
      _instance = instance;
      _listener = listener;
      _handlers = handlers;
      _taskRunner = taskRunner;
   }

   public EndpointAddress Address => _listener.Address;

   public Task StartAsync()
   {
      State.Assert(!_listening);
      _listener.StartListening(StartConnectionHandler);
      _listening = true;
      this.Log().Info($"Transport server listening at {Address.Uri}");
      return Task.CompletedTask;
   }

   public async Task StopAsync()
   {
      if(!_listening) return;
      _listening = false;
      _handlers.CloseRemoteAdmission();
      await _handlers.AwaitRemoteExecutionsAsync().caf();
      //Listening stops before the wait for the connections to end, so that no new connection can prolong the wait.
      try { await _listener.StopListeningAsync().caf(); }
      finally
      {
         await _stopAccepting.CancelAsync().caf();
         await EndConnectionsAsync().caf();
      }

      this.Log().Info($"Transport server at {Address.Uri} stopped");
   }

   async Task EndConnectionsAsync()
   {
      var connections = _monitor.Locked(() => _connections.ToArray());
      var allEnded = Task.WhenAll(connections);
      await allEnded.WaitAsync(ClientCloseTimeout, _handlers.Clock).caf(ConfigureAwaitOptions.SuppressThrowing);
      if(connections.Count(it => !it.IsCompleted) is var open and not 0)
         this.Log().Warning($"The transport server at {Address.Uri} closes {open} connection(s), because the client did not close them within {ClientCloseTimeout.TotalSeconds:0} seconds after the server had completed all requests. If such a client has not read the response to a call, it does not know the outcome of the call.");

      await _clientCloseWaitCancellation.CancelAsync().caf();
      await allEnded.caf();
   }

   public async ValueTask DisposeAsync()
   {
      await StopAsync().caf();
      await _listener.DisposeAsync().caf();
      _stopAccepting.Dispose();
      _clientCloseWaitCancellation.Dispose();
   }

   void StartConnectionHandler(Stream accepted)
   {
      var servingTask = _taskRunner.RunAsync($"Serving a connection at {Address.Uri}", () => ServeAndDisposeConnectionAsync(accepted));
      _monitor.Locked(() => _connections.Add(servingTask));
      _ = RemoveAfterCompletionAsync(servingTask);
   }

   async Task RemoveAfterCompletionAsync(Task servingTask)
   {
      await servingTask.caf();
      _monitor.Locked(() => _connections.Remove(servingTask));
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
            if(!_peers.TryGetValue(introduction.ClientInstanceId, out var serverPeer)) _peers.Add(introduction.ClientInstanceId, serverPeer = new ServerPeer());
            serverPeer.Connections++;
            return serverPeer;
         });
         try
         {
            await ServerConnection.ServeAsync(connection, _instance, peer, introduction.ConnectionNumber, _handlers, stopAccepting: token, _clientCloseWaitCancellation.Token).caf();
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
      catch(Exception exception) when(exception is InvalidDataException or FormatException or ArgumentOutOfRangeException or System.Text.DecoderFallbackException)
      {
         this.Log().Warning(exception, "Closed a connection with an invalid protocol frame.");
      }
      catch(OperationCanceledException) when(_stopAccepting.IsCancellationRequested) {} //The stop cancelled the negotiation, or the wait for the client to close the connection.
      catch(IOException exception) when(ConnectionErrors.IsDisconnect(exception)) {} //The server closed the connection, the client closed its end, or the client disappeared while it was connected. The client detects and handles the failure.
   }

   async Task RejectIncompatibleClientAsync(byte clientProtocolVersion, Stream connection, CancellationToken token)
   {
      this.Log().Warning($"Rejected the connection of a client that uses version {clientProtocolVersion} of Compze's transport protocol, because the endpoint listening at {Address.Uri} uses version {ExchangeFraming.Version}. {ProtocolVersionDifference.GetUpgradeGuidance(localProtocolVersion: ExchangeFraming.Version, peerProtocolVersion: clientProtocolVersion, peerProcessDescription: "the client's process")}");
      await ExchangeFraming.RejectIncompatibleClientAsync(connection, token).caf();
   }
}
