using Compze.Threading.Tasks;
using Compze.Internals.Logging;
using Compze.Tessaging._internal.Transport;
using Compze.Tessaging.Endpoints._private;
using Compze.Threading;

namespace Compze.Tessaging._private.Transport.FramedConnections;

sealed class ServerConnection
{
   readonly ServerConnectionStream _stream;
   readonly EndpointInstance _instance;
   readonly ServerPeer _peer;
   readonly TransportRequestHandlerMap _handlers;
   readonly CancellationToken _remoteAdmissionClosed;
   readonly CancellationToken _forcedStop;
   readonly IAwaitableMonitor _state = IAwaitableMonitor.New();
   readonly SemaphoreSlim _writer;
   readonly Dictionary<ulong, Request> _requests = [];
   ulong _lastId;
   int _executing;

   ServerConnection(ServerConnectionStream stream, EndpointInstance instance, ServerPeer peer, TransportRequestHandlerMap handlers, SemaphoreSlim writer)
   {
      _stream = stream;
      _instance = instance;
      _peer = peer;
      _handlers = handlers;
      _remoteAdmissionClosed = handlers.AdmissionClosed;
      _forcedStop = handlers.ForcedStop;
      _writer = writer;
   }

   internal static async Task ServeAsync(ServerConnectionStream stream, EndpointInstance instance, ServerPeer peer, ulong connectionNumber, TransportRequestHandlerMap handlers, CancellationToken stopAccepting, CancellationToken clientCloseWaitCancellation)
   {
      using var writer = new SemaphoreSlim(1, 1);
      var connection = new ServerConnection(stream, instance, peer, handlers, writer);
      if(peer.TrySupersedeWith(connection, connectionNumber))
         await connection.ReadRequestsAsync(stopAccepting, clientCloseWaitCancellation).caf();
      else
         connection.Log().Info($"Did not serve connection {connectionNumber} of a client instance: the instance has opened a newer one.");
   }

   internal void Close() => _stream.Dispose();

   async Task ReadRequestsAsync(CancellationToken stopAccepting, CancellationToken clientCloseWaitCancellation)
   {
      using var disconnected = CancellationTokenSource.CreateLinkedTokenSource(_forcedStop);
      await _peer.Reader.WaitAsync(stopAccepting).caf();
      try
      {
         stopAccepting.ThrowIfCancellationRequested();
         //Only the end of the connection cancels the acceptance, not the server's stop. As soon as the client has received the
         //acceptance, it sends requests, so it must then also receive the stop notice.
         await ExchangeFraming.AcceptAsync(_stream, _instance, clientCloseWaitCancellation).caf();
         await using var stopNotice = _remoteAdmissionClosed.Register(() => StartWritingStopNotice(disconnected.Token)).caf();
         while(true)
         {
            var (id, request) = await ExchangeFraming.ReadRequestOrCancellationAsync(_stream, _peer, _handlers.Clock, clientCloseWaitCancellation).caf();
            if(request == null) Cancel(id);
            else Start(id, request, disconnected.Token);
         }
      }
      finally
      {
         //As soon as this reader has ended, another connection from the same client may start to read. The work that was admitted
         //through this connection still occupies its slots on the shared peer until it has finished.
         var cancellation = disconnected.CancelAsync();
         _peer.Reader.Release();
         await cancellation.caf();
         await _state.TryAwaitAsync(() => _executing == 0).caf();
      }
   }

   void StartWritingStopNotice(CancellationToken disconnected)
   {
      _state.Update(() => { _executing++; });
      _ = Task.Run(() => WriteStopNoticeAsync(disconnected), CancellationToken.None);
   }

   async Task WriteStopNoticeAsync(CancellationToken disconnected)
   {
      try
      {
         await _writer.WaitAsync(disconnected).caf();
         try { await ExchangeFraming.WriteStopNoticeAsync(_stream, disconnected).caf(); }
         finally { _writer.Release(); }
      }
#pragma warning disable CA1031 // If the notice can't be sent to a client, its connection has already ended, or is closed here.
      catch(Exception failure)
#pragma warning restore CA1031
      {
         await CloseAfterFailureAsync(failure, "The server could not notify a client that it is stopping.", disconnected).caf();
      }
      finally { _state.Update(() => { _executing--; }); }
   }

   async Task CloseAfterFailureAsync(Exception failure, string consequence, CancellationToken disconnected)
   {
      //Determined before the connection is closed, because closing it ends its reader, and that cancels the token.
      var hasConnectionEnded = disconnected.IsCancellationRequested || IsDisconnect(failure);
      await _stream.DisposeAsync().caf();
      if(!hasConnectionEnded) this.Log().Error(failure, consequence);

      static bool IsDisconnect(Exception failure) => failure is IOException ended && ConnectionErrors.IsDisconnect(ended);
   }

   void Cancel(ulong id) => _state.Update(() =>
   {
      if(id > _lastId) throw new InvalidDataException("A cancellation arrived before the request that it cancels.");
      if(_requests.TryGetValue(id, out var request) && request.IsTypermedia) request.Cancel();
   });

   void Start(ulong id, TransportRequest request, CancellationToken disconnected)
   {
      var execution = _state.Update(() =>
      {
         if(id <= _lastId || _requests.Count >= ExchangeFraming.Window)
            throw new InvalidDataException("Invalid exchange id or outstanding request count.");
         _lastId = id;
         var pending = new Request(request, disconnected);
         _requests.Add(id, pending);
         _executing++;
         return pending;
      });
      _ = Task.Run(() => ServeRequestAsync(id, request, execution, disconnected), CancellationToken.None);
   }

   async Task ServeRequestAsync(ulong id, TransportRequest request, Request execution, CancellationToken disconnected)
   {
      try
      {
         using var admission = CancellationTokenSource.CreateLinkedTokenSource(execution.Token, _remoteAdmissionClosed);
         var dispatched = await _peer.TryExecuteAsync(request.Kind == TransportRequestKind.BestEffortTevent,
            () => _handlers.DispatchRemoteAsync(request, ReplyAsync, execution.Token), admission.Token).caf();
         if(!dispatched && !disconnected.IsCancellationRequested)
         {
            await ReplyAsync(_remoteAdmissionClosed.IsCancellationRequested ? TransportResponse.Stopping
                                : TransportResponse.Failure(TransportOutcome.RejectedBeforeExecution, "Cancelled", "The caller cancelled the call before it was executed.")).caf();
         }
      }
#pragma warning disable CA1031 // An exchange that couldn't be finished has no other way to reply. Closing the connection ends every exchange that is still pending on it.
      catch(Exception failure)
#pragma warning restore CA1031
      {
         await CloseAfterFailureAsync(failure, $"The server could not finish exchange {id}.", disconnected).caf();
      }
      finally
      {
         _state.Update(() => _requests.Remove(id));
         try { await execution.DisposeAsync().caf(); }
         finally { _state.Update(() => _executing--); }
      }

      async Task ReplyAsync(TransportResponse response)
      {
         var frame = ExchangeFraming.EncodeResponse(response);
         await _writer.WaitAsync(disconnected).caf();
         try
         {
            //A client may send its next request as soon as it receives this reply, even before WriteAsync resumes.
            _state.Update(() => _requests.Remove(id));
            await frame.WriteAsync(_stream, id, disconnected).caf();
         }
         finally { _writer.Release(); }
      }
   }

   sealed class Request(TransportRequest request, CancellationToken disconnected) : IAsyncDisposable
   {
      readonly CancellationTokenSource _source = CancellationTokenSource.CreateLinkedTokenSource(disconnected);
      Task? _cancellation;
      internal bool IsTypermedia { get; } = TransportRequest.IsTypermedia(request.Kind);
      internal CancellationToken Token => _source.Token;
      internal void Cancel() => _cancellation ??= _source.CancelAsync();
      public async ValueTask DisposeAsync()
      {
         try { if(_cancellation != null) await _cancellation.caf(); }
         finally { _source.Dispose(); }
      }
   }
}
