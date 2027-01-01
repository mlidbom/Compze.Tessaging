using System.Net.Sockets;
using Compze.Internals.Contracts;
using Compze.Internals.Logging;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Threading;
using Compze.Tessaging.Typermedia;

namespace Compze.Tessaging._private.Transport.FramedConnections;

sealed class ClientConnection : IAsyncDisposable
{
   //review: Within a second of failing in the across-machines lab on 2026-12-02, with wire version 2, while the server's acceptance
   //   waited for a superseded connection's reader. Since version 3 the acceptance no longer waits for it, but the budget deserves a look.
   static readonly TimeSpan DefaultOpenAndNegotiateTimeout = TimeSpan.FromSeconds(10);

   readonly IConnectionOpener _opener;
   readonly EndpointAddress _address;
   readonly ExchangeFraming.ClientIntroduction _introduction;
   readonly Action<ClientConnection> _onRetired;
   readonly ConnectionLog _log;
   readonly TimeSpan _openAndNegotiateTimeout;
   readonly IAwaitableMonitor _state = IAwaitableMonitor.New();
   readonly CancellationTokenSource _closing = new();
   readonly LinkedList<Exchange> _writeQueue = [];
   readonly Dictionary<ulong, Exchange> _inFlight = [];
   readonly Queue<ulong> _cancellations = [];
   Stream? _stream;
   int _window;
   EndpointInstance? _reachedInstance;
   ulong _lastId;
   Exception? _closed;
   bool _closedByDisposal;
   bool _isServerStopping;
   int _runningThreadCount;

   internal ClientConnection(IConnectionOpener opener, EndpointAddress address, ExchangeFraming.ClientIntroduction introduction, Action<ClientConnection> onRetired, ConnectionLog log, TimeSpan? openAndNegotiateTimeout = null)
   {
      _opener = opener;
      _address = address;
      _introduction = introduction;
      _onRetired = onRetired;
      _log = log;
      _openAndNegotiateTimeout = openAndNegotiateTimeout ?? DefaultOpenAndNegotiateTimeout;
   }

   internal void Start()
   {
      _state.Update(() => { _runningThreadCount = 1; });
      StartThread(RunReader, "reader");
   }

   internal TransportResponse? ExchangeSynchronously(TransportRequest request, RequestDestination destination, CancellationToken token)
   {
      var exchange = new Exchange(ExchangeFraming.EncodeRequest(request), destination, TransportRequest.IsTypermedia(request.Kind), isAsync: false);
      if(!TryEnqueue(exchange)) return null;
      try { _state.TryAwait(() => exchange.HasEnded, token); }
      catch(OperationCanceledException) when(token.IsCancellationRequested) { Abandon(exchange, token); }
      return _state.Read(exchange.GetOutcome);
   }

   internal async Task<TransportResponse?> ExchangeAsync(TransportRequest request, RequestDestination destination, CancellationToken token)
   {
      var exchange = new Exchange(ExchangeFraming.EncodeRequest(request), destination, TransportRequest.IsTypermedia(request.Kind), isAsync: true);
      if(!TryEnqueue(exchange)) return null;
      using var cancellationRegistration = token.Register(() => Abandon(exchange, token));
      return await exchange.Completion.caf();
   }

   bool TryEnqueue(Exchange exchange) => _state.Update(() =>
   {
      if(_reachedInstance != null && exchange.TryFailForInstanceMismatch(_reachedInstance)) return true;
      if(_isServerStopping)
      {
         exchange.Complete(TransportResponse.Stopping);
         return true;
      }
      if(_closed != null) return false;
      exchange.QueueNode = _writeQueue.AddLast(exchange);
      return true;
   });

   void Abandon(Exchange exchange, CancellationToken token) => _state.Update(() =>
   {
      if(exchange.HasEnded) return;
      var mayHaveBeenSent = exchange.Id != 0;
      if(!mayHaveBeenSent) _writeQueue.Remove(exchange.QueueNode!);
      else if(exchange.IsTypermedia) _cancellations.Enqueue(exchange.Id);
      exchange.Fail(new RemoteCallCanceledException(mayHaveBeenSent, token));
   });

   internal PeerExchangeFailedException CreatePreSendFailure() => _state.Read(() =>
   {
      var details = $"Could not send to {_address}: {_closed!.Message}";
      return IsConnectionFailure ? PeerExchangeFailedException.FromUnreachablePeer(details, _closed) : PeerExchangeFailedException.FromSendPreparationFailure(details, _closed);
   });

   PeerExchangeFailedException CreateMissingReplyFailure() =>
      IsConnectionFailure ? PeerExchangeFailedException.FromLostConnection(_address, _closed!) : PeerExchangeFailedException.FromMissingReply(_address, _closed!);

   bool IsConnectionFailure => _closed is IOException or SocketException or TimeoutException;

   internal bool CanReconnect => _state.Read(() => !_closedByDisposal && _closed is not (NoServerAtAddressException or UnauthorizedAccessException or InvalidDataException or ProtocolVersionMismatchException));

   void StartThread(Action work, string role) =>
      new Thread(() => RunUntilClosed(work)) { IsBackground = true, Name = $"Compze.Tessaging connection to {_address}: {role}" }.Start();

#pragma warning disable CA1031 // A thread's entry point. Any exception that ends the thread's work closes the connection, and every exchange on the connection reports it to its caller.
   void RunUntilClosed(Action work)
   {
      try { work(); }
      catch(Exception exception) { Close(exception); }
      finally { _state.Update(() => { _runningThreadCount--; }); }
   }
#pragma warning restore CA1031

   void RunReader()
   {
      var stream = OpenAndNegotiate();
      StartWriter();
      ReadReplies(stream);
   }

   Stream OpenAndNegotiate()
   {
      using var opening = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
      using var openingTimer = DedicatedThreadTimer.Schedule(_openAndNegotiateTimeout, opening.Cancel);
      var stream = RunWithOpeningTimeout(opening, "the connection to be established", OpenStream);
      var acceptance = RunWithOpeningTimeout(opening, "the endpoint to respond to the negotiation", token => Negotiate(stream, token));
      _state.Update(() =>
      {
         _window = Math.Min(acceptance.ServerWindow, ExchangeFraming.Window);
         _reachedInstance = acceptance.Instance;
         FailQueuedRequestsForOtherInstances(acceptance.Instance);
      });
      return stream;
   }

   ExchangeFraming.Acceptance Negotiate(Stream stream, CancellationToken opening)
   {
      ExchangeFraming.Acceptance acceptance;
      using(opening.Register(stream.Dispose)) acceptance = ExchangeFraming.NegotiateAsClient(stream, _introduction);
      opening.ThrowIfCancellationRequested(); //Cancellation may have closed the stream just as the negotiation ended.
      return acceptance;
   }

   void FailQueuedRequestsForOtherInstances(EndpointInstance reached)
   {
      foreach(var exchange in _writeQueue.ToList())
         if(exchange.TryFailForInstanceMismatch(reached)) _writeQueue.Remove(exchange.QueueNode!);
   }

   T RunWithOpeningTimeout<T>(CancellationTokenSource opening, string operationDescription, Func<CancellationToken, T> step)
   {
      try { return step(opening.Token); }
      catch(Exception exception) when(opening.IsCancellationRequested && !_closing.IsCancellationRequested)
      {
         var timeout = new TimeoutException($"Could not open and negotiate a connection to {_address} within {_openAndNegotiateTimeout.TotalSeconds:0} seconds: it waited for {operationDescription}.", exception);
         _log.ReportFailure(this.Log(), timeout, "Gave up opening a connection. The requests that waited for it are sent over a new connection.");
         throw timeout;
      }
   }

   Stream OpenStream(CancellationToken opening)
   {
      var stream = _opener.OpenConnection(_address, opening);
      var wasClosedDuringOpening = _state.Update(() =>
      {
         if(_closed != null) return true;
         _stream = stream;
         return false;
      });
      if(!wasClosedDuringOpening) return stream;

      stream.Dispose();
      throw new OperationCanceledException("The connection was closed while it was being opened.");
   }

   void StartWriter()
   {
      var start = _state.Update(() =>
      {
         if(_closed != null) return false;
         _runningThreadCount++;
         return true;
      });
      if(start) StartThread(WriteFrames, "writer");
   }

   void ReadReplies(Stream stream)
   {
      bool isFinished;
      do
      {
         var (id, reply) = ExchangeFraming.ReadResponseOrStopNotice(stream);
         isFinished = _state.Update(() =>
         {
            if(reply == null) StopSendingRequests();
            else CompleteExchange(id, reply);
            return _isServerStopping && _inFlight.Count == 0;
         });
      } while(!isFinished);
      Close(new IOException($"The endpoint at {_address} is stopping, and has replied to every request sent to it."));
   }

   void StopSendingRequests()
   {
      _isServerStopping = true;
      foreach(var exchange in _writeQueue) exchange.Complete(TransportResponse.Stopping);
      _writeQueue.Clear();
   }

   void CompleteExchange(ulong id, TransportResponse reply)
   {
      if(!_inFlight.Remove(id, out var exchange)) throw new InvalidDataException($"No outstanding request has exchange id {id}.");
      exchange.Complete(reply);
   }

   void WriteFrames()
   {
      var stream = _state.Read(() => _stream)._assert().NotNull();
      while(_state.UpdateWhen(() => _closed != null || HasWritableFrame, DequeueFrameIfOpen) is {} frame)
      {
         if(frame.Encoded is null) ExchangeFraming.WriteCancellation(stream, frame.Id);
         else frame.Encoded.Write(stream, frame.Id);
      }
   }

   bool HasWritableFrame => _cancellations.Count != 0 || (_writeQueue.Count != 0 && _inFlight.Count < _window && (_lastId < ulong.MaxValue || _inFlight.Count == 0));

   (ulong Id, ExchangeFraming.EncodedFrame? Encoded)? DequeueFrameIfOpen()
   {
      if(_closed != null) return null;
      if(_cancellations.TryDequeue(out var cancellation)) return (cancellation, null);
      if(_lastId == ulong.MaxValue) throw new IOException("The connection exhausted its exchange ids and drained its outstanding replies.");
      var next = _writeQueue.First!.Value;
      _writeQueue.RemoveFirst();
      next.QueueNode = null;
      next.Id = checked(++_lastId);
      _inFlight.Add(next.Id, next);
      return (next.Id, next.Frame);
   }

   public async ValueTask DisposeAsync()
   {
      Close(new ObjectDisposedException(nameof(FramedConnectionEndpointTransportClient)), isDisposal: true);
      await _state.TryAwaitAsync(() => _runningThreadCount == 0).caf();
      _closing.Dispose();
   }

   void Close(Exception cause, bool isDisposal = false)
   {
      Stream? stream = null;
      var isFirstClose = _state.Update(() =>
      {
         if(_closed != null) return false;
         _closed = cause;
         _closedByDisposal = isDisposal;
         stream = _stream;
         foreach(var exchange in _writeQueue) exchange.Complete(reply: null);
         foreach(var exchange in _inFlight.Values) exchange.Fail(CreateMissingReplyFailure());
         _writeQueue.Clear();
         _inFlight.Clear();
         _cancellations.Clear();
         return true;
      });
      if(!isFirstClose) return;

      _onRetired(this);
      _closing.Cancel();
      stream?.Dispose();
   }

   sealed class Exchange(ExchangeFraming.EncodedFrame frame, RequestDestination destination, bool isTypermedia, bool isAsync)
   {
      readonly RequestDestination _destination = destination;
      readonly TaskCompletionSource<TransportResponse?>? _completion = isAsync ? new(TaskCreationOptions.RunContinuationsAsynchronously) : null;
      TransportResponse? _reply;
      Exception? _failure;

      internal ExchangeFraming.EncodedFrame Frame { get; } = frame;
      internal bool IsTypermedia { get; } = isTypermedia;
      internal LinkedListNode<Exchange>? QueueNode { get; set; }
      internal ulong Id { get; set; }
      internal bool HasEnded { get; private set; }

      internal Task<TransportResponse?> Completion => _completion._assert().NotNull().Task;

      internal void Complete(TransportResponse? reply)
      {
         if(HasEnded) return;
         HasEnded = true;
         _reply = reply;
         _completion?.TrySetResult(reply);
      }

      internal void Fail(Exception failure)
      {
         if(HasEnded) return;
         HasEnded = true;
         _failure = failure;
         _completion?.TrySetException(failure);
      }

      internal bool TryFailForInstanceMismatch(EndpointInstance reached)
      {
         if(_destination.FindInstanceMismatch(reached) is not {} mismatch) return false;
         Fail(mismatch);
         return true;
      }

      internal TransportResponse? GetOutcome()
      {
         State.Assert(HasEnded);
         return _failure == null ? _reply : throw _failure;
      }
   }
}
