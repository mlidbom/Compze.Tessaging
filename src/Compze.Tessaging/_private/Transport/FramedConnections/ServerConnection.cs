using Compze.Threading.Tasks;
using Compze.Internals.Logging;
using Compze.Tessaging._internal.Transport;
using Compze.Threading;

namespace Compze.Tessaging._private.Transport.FramedConnections;

///<summary>The reader owns framing and starts each registered request off its thread. Completed handlers take turns<br/>
/// writing a whole reply. A slow handler never holds the reader or writer.</summary>
///<remarks>When the endpoint begins to stop, the client is told so on the connection, or as soon as the connection has been accepted. The reader<br/>
/// goes on: it reads, and has rejected, every request that the client had sent by then. The client closes the connection once it has the reply<br/>
/// to every one, and that ends the reader. So nothing the client writes goes unread, and it knows of every request whether it was executed.</remarks>
sealed class ServerConnection
{
   readonly ServerConnectionStream _stream;
   readonly ServerPeer _peer;
   readonly TransportRequestHandlerMap _handlers;
   readonly CancellationToken _remoteAdmissionClosed;
   readonly CancellationToken _forcedStop;
   readonly IAwaitableMonitor _state = IAwaitableMonitor.New();
   readonly SemaphoreSlim _writer;
   readonly Dictionary<ulong, Request> _requests = [];
   ulong _lastId;
   int _executing;

   ServerConnection(ServerConnectionStream stream, ServerPeer peer, TransportRequestHandlerMap handlers, SemaphoreSlim writer)
   {
      _stream = stream;
      _peer = peer;
      _handlers = handlers;
      _remoteAdmissionClosed = handlers.AdmissionClosed;
      _forcedStop = handlers.ForcedStop;
      _writer = writer;
   }

   ///<summary>Serves connection <paramref name="connectionNumber"/> of the client instance <paramref name="peer"/> stands<br/>
   /// for, until it ends. A straggler is not served at all: see <see cref="ServerPeer.TrySupersedeWith"/>.</summary>
   ///<param name="stream">The connection's stream.</param>
   ///<param name="peer">The client instance that opened the connection.</param>
   ///<param name="connectionNumber">Which of the client instance's connections this is.</param>
   ///<param name="handlers">What serves the requests.</param>
   ///<param name="stopAccepting">Cancelled when the server accepts no more connections: this one isn't accepted either, unless it has been by then.</param>
   ///<param name="stopWaitingForClient">Cancelled when the server no longer waits for the client to close the connection.</param>
   internal static async Task ServeAsync(ServerConnectionStream stream, ServerPeer peer, ulong connectionNumber, TransportRequestHandlerMap handlers, CancellationToken stopAccepting, CancellationToken stopWaitingForClient)
   {
      using var writer = new SemaphoreSlim(1, 1);
      var connection = new ServerConnection(stream, peer, handlers, writer);
      if(peer.TrySupersedeWith(connection, connectionNumber))
         await connection.ReadRequestsAsync(stopAccepting, stopWaitingForClient).caf();
      else
         connection.Log().Info($"Did not serve connection {connectionNumber} of a client instance: the instance has opened a newer one.");
   }

   ///<summary>Closes the connection under its reader, which then stops as it does when its client is gone: it signals<br/>
   /// the connection's running typermedia calls, and releases the peer's reader slot.</summary>
   internal void Close() => _stream.Dispose();

   async Task ReadRequestsAsync(CancellationToken stopAccepting, CancellationToken stopWaitingForClient)
   {
      using var disconnected = CancellationTokenSource.CreateLinkedTokenSource(_forcedStop);
      await _peer.Reader.WaitAsync(stopAccepting).caf();
      try
      {
         stopAccepting.ThrowIfCancellationRequested();
         //Only the connection's end cancels the acceptance. The client sends requests as soon as it has it, so it must then get the stop notice too.
         await ExchangeFraming.AcceptAsync(_stream, stopWaitingForClient).caf();
         await using var stopNotice = _remoteAdmissionClosed.Register(() => StartWritingStopNotice(disconnected.Token)).caf();
         while(true)
         {
            var (id, request) = await ExchangeFraming.ReadRequestOrCancellationAsync(_stream, _peer, _handlers.Clock, stopWaitingForClient).caf();
            if(request == null) Cancel(id);
            else Start(id, request, disconnected.Token);
         }
      }
      finally
      {
         //Another connection may begin reading as soon as this reader ends. The retiring connection's admitted
         //work still owns its slots on the same peer until it finishes.
         var cancelling = disconnected.CancelAsync();
         _peer.Reader.Release();
         await cancelling.caf();
         await _state.TryAwaitAsync(() => _executing == 0).caf();
      }
   }

   ///<summary>Writes the stop notice off the thread that stops the endpoint, in turn with the replies.</summary>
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
#pragma warning disable CA1031 // A client that can't be told is one whose connection has ended, or ends now.
      catch(Exception failure)
#pragma warning restore CA1031
      {
         await CloseAfterFailureAsync(failure, "The server could not tell a client that it is stopping.", disconnected).caf();
      }
      finally { _state.Update(() => { _executing--; }); }
   }

   ///<summary>Closes the connection, on which a write has failed with <paramref name="failure"/>, and logs it unless the connection had ended.</summary>
   async Task CloseAfterFailureAsync(Exception failure, string consequence, CancellationToken disconnected)
   {
      //Determined before closing the connection, which ends its reader, which cancels the token.
      var hasConnectionEnded = disconnected.IsCancellationRequested || IsDisconnect(failure);
      await _stream.DisposeAsync().caf();
      if(!hasConnectionEnded) this.Log().Error(failure, consequence);

      static bool IsDisconnect(Exception failure) => failure is IOException ended && ConnectionErrors.IsDisconnect(ended);
   }

   void Cancel(ulong id) => _state.Update(() =>
   {
      if(id > _lastId) throw new InvalidDataException("Cancellation preceded its request.");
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
                                : TransportResponse.Failure(TransportOutcome.RejectedBeforeExecution, "Cancelled", "The caller cancelled before dispatch.")).caf();
         }
      }
#pragma warning disable CA1031 // An unfinished exchange has no second reply path. Closing the connection settles every still-pending id.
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
            //A client may send its next request the instant it receives this reply, even before WriteAsync resumes.
            _state.Update(() => _requests.Remove(id));
            await frame.WriteAsync(_stream, id, disconnected).caf();
         }
         finally { _writer.Release(); }
      }
   }

   sealed class Request(TransportRequest request, CancellationToken disconnected) : IAsyncDisposable
   {
      readonly CancellationTokenSource _source = CancellationTokenSource.CreateLinkedTokenSource(disconnected);
      Task? _cancelling;
      internal bool IsTypermedia { get; } = TransportRequest.IsTypermedia(request.Kind);
      internal CancellationToken Token => _source.Token;
      internal void Cancel() => _cancelling ??= _source.CancelAsync();
      public async ValueTask DisposeAsync()
      {
         try { if(_cancelling != null) await _cancelling.caf(); }
         finally { _source.Dispose(); }
      }
   }
}
