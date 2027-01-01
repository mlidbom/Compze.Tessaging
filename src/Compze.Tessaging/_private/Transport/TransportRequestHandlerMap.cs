using Compze.Internals.Contracts;
using Compze.Internals.Logging;
using Compze.Tessaging.TessageBus._private.Inbox;
using Compze.Tessaging.Typermedia._private;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Threading.Tasks;
using Compze.TypeIdentifiers;
using Compze.Tessaging._private.Transport.Advertisement;

namespace Compze.Tessaging._private.Transport;

sealed class TransportRequestHandlerMap : IDisposable
{
   public static void RegisterWith(IComponentRegistrar registrar) =>
      registrar.Register(
         Singleton.For<TransportRequestHandlerMap>()
                  .CreatedBy((EndpointInformationQueryExecutor endpointDiscoveryQueryExecutor, ITypeMap typeMap, IComponentSet<ITransportRequestHandlerContribution> contributions, TimeProvider clock)
                                => new TransportRequestHandlerMap(endpointDiscoveryQueryExecutor, typeMap, contributions, clock)));

   internal TimeProvider Clock { get; }
   readonly ITypeMap _typeMap;
   readonly IReadOnlyDictionary<TransportRequestKind, TransportRequestHandler> _handlers;

   TransportRequestHandlerMap(EndpointInformationQueryExecutor endpointDiscoveryQueryExecutor, ITypeMap typeMap, IEnumerable<ITransportRequestHandlerContribution> contributions, TimeProvider clock)
   {
      Clock = clock;
      _typeMap = typeMap;
      _remote = new RequestAdmission(clock);
      _loopback = new RequestAdmission(clock);
      var handlers = new Dictionary<TransportRequestKind, TransportRequestHandler>
      {
         [TransportRequestKind.EndpointDiscoveryQuery] = CreateEndpointDiscoveryQueryHandler(endpointDiscoveryQueryExecutor, typeMap)
      };

      foreach(var contribution in contributions)
      {
         foreach(var (requestKind, handler) in contribution.RequestHandlers)
         {
            State.Assert(!handlers.ContainsKey(requestKind), $"Two contributions register a handler for {requestKind}. Each request kind must have exactly one handler.");
            handlers.Add(requestKind, handler);
         }
      }

      _handlers = handlers;
      ForcedStop = _stopCalls.Token;
   }

   readonly RequestAdmission _remote;
   readonly RequestAdmission _loopback;
   readonly CancellationTokenSource _admissionClosed = new();
   readonly CancellationTokenSource _stopCalls = new();
   readonly CancellationTokenSource _handOverTueries = new();
   internal CancellationToken AdmissionClosed => _admissionClosed.Token;
   internal CancellationToken ForcedStop { get; }
   internal Task CancelAdmittedCallsAsync() => _stopCalls.CancelAsync();

   ///<summary>Cancels the tueries of other endpoints and clients, whose callers then send them to this endpoint's successor.</summary>
   internal Task CancelRemoteTueriesForHandoverAsync() => _handOverTueries.CancelAsync();

   internal void CloseRemoteAdmission()
   {
      _remote.Close();
      _admissionClosed.Cancel();
   }

   internal Task AwaitRemoteExecutionsAsync() => _remote.AwaitDrainedAsync();

   internal void CloseLoopbackAdmission() => _loopback.Close();

   internal Task CloseLoopbackAndDrainAsync()
   {
      CloseLoopbackAdmission();
      return _loopback.AwaitDrainedAsync();
   }

   internal string DescribeExecutingRequests()
   {
      return Describe(_remote, "Requests of other endpoints and clients") + Describe(_loopback, "Requests that it sent to itself");

      string Describe(RequestAdmission admission, string origin) =>
         admission.Executing is { Count: > 0 } executing
            ? $" {origin} that it is still executing: {string.Join("; ", executing.OrderByDescending(it => it.ElapsedTime).Select(it => it.Describe(_typeMap)))}."
            : "";
   }

   internal Task DispatchRemoteAsync(TransportRequest request, Func<TransportResponse, Task> reply, CancellationToken abandoned) =>
      DispatchAsync(_remote, request, reply, abandoned);

   internal Task DispatchLoopbackAsync(TransportRequest request, Func<TransportResponse, Task> reply, CancellationToken abandoned) =>
      DispatchAsync(_loopback, request, reply, abandoned);

   internal TransportResponse DispatchLoopback(TransportRequest request, SynchronousTransportRequestHandler execute, CancellationToken abandoned)
   {
      if(_loopback.TryAdmit(request) is not {} execution) return TransportResponse.Stopping;
      try { return Execute(execution, execute, abandoned); }
      finally { _loopback.OnExecutionFinished(execution); }
   }

   TransportResponse Execute(ExecutingRequest execution, SynchronousTransportRequestHandler handler, CancellationToken abandoned)
   {
      var request = execution.Request;
      if(request.Budget is { Expired: true }) return TransportResponse.Expired;
      try
      {
         if(request.Budget is not {} budget) return TransportResponse.Success(handler(request, null, ForcedStop));
         if(abandoned.IsCancellationRequested) return TransportResponse.Failure(TransportOutcome.RejectedBeforeExecution, "Cancelled", "The call was cancelled before it was executed.");
         using var lifetime = RemoteCallLifetime.CreateForSynchronousExecution(budget, abandoned, _stopCalls.Token);
         try { return TransportResponse.Success(handler(request, lifetime, ForcedStop)); }
         catch(OperationCanceledException) when(lifetime.DeadlineExpired)
         {
            return TransportResponse.DeadlineExpiredDuringExecution();
         }
      }
#pragma warning disable CA1031 // An admitted request's failure is returned as a response, as in asynchronous dispatch.
      catch(Exception exception)
#pragma warning restore CA1031
      {
         return CreateFailureResponse(execution, exception, isCancelledByHandover: false);
      }
   }

   async Task DispatchAsync(RequestAdmission admission, TransportRequest request, Func<TransportResponse, Task> reply, CancellationToken abandoned)
   {
      if(admission.TryAdmit(request) is not {} execution)
      {
         await reply(TransportResponse.Stopping).caf();
         return;
      }

      Task replyTask;
      try
      {
         var response = admission == _loopback
                           ? await Task.Run(() => ExecuteAsync(execution, abandoned, handover: CancellationToken.None), CancellationToken.None).caf()
                           : await ExecuteAsync(execution, abandoned, handover: GetHandoverToken(request.Kind)).caf();
         replyTask = reply(response);
      }
      finally { admission.OnExecutionFinished(execution); }

      //The transport owns the write until it completes or the client disconnects. This wait comes after the execution has been
      //reported as finished, so a client that has stopped reading can't block the endpoint's draining.
      await replyTask.caf();
   }

   CancellationToken GetHandoverToken(TransportRequestKind kind) => kind == TransportRequestKind.TypermediaTuery ? _handOverTueries.Token : CancellationToken.None;

   async Task<TransportResponse> ExecuteAsync(ExecutingRequest execution, CancellationToken abandoned, CancellationToken handover)
   {
      var request = execution.Request;
      if(request.Budget is { Expired: true }) return TransportResponse.Expired;
      if(!_handlers.TryGetValue(request.Kind, out var handler))
         return TransportResponse.Failure(TransportOutcome.RejectedBeforeExecution, "UnsupportedRequestKind", $"This endpoint does not serve {request.Kind}.");

      RemoteCallLifetime? lifetime = null;
      try
      {
         if(request.Budget is not {} budget) return TransportResponse.Success(await handler(request, null, ForcedStop).caf());
         if(abandoned.IsCancellationRequested) return TransportResponse.Failure(TransportOutcome.RejectedBeforeExecution, "Cancelled", "The call was cancelled before it was executed.");
         lifetime = RemoteCallLifetime.CreateForExecution(budget, abandoned, _stopCalls.Token, handover);
         try { return TransportResponse.Success(await handler(request, lifetime, ForcedStop).caf()); }
         catch(OperationCanceledException) when(lifetime.DeadlineExpired)
         {
            return TransportResponse.DeadlineExpiredDuringExecution();
         }
         finally { await lifetime.DisposeAsync().caf(); }
      }
#pragma warning disable CA1031 // An admitted request's failure is returned to its caller.
      catch(Exception exception)
#pragma warning restore CA1031
      {
         return CreateFailureResponse(execution, exception, isCancelledByHandover: lifetime is { IsCancelledByHandover: true });
      }
   }

   TransportResponse CreateFailureResponse(ExecutingRequest execution, Exception exception, bool isCancelledByHandover)
   {
      switch(exception)
      {
         case TypermediaRequestRejectedException rejection:
            return TransportResponse.Failure(TransportOutcome.RejectedBeforeExecution, rejection.InnerException!);
         case TypermediaHandlerFailureException failure:
            return TransportResponse.HandlerFailed(failure.InnerException!);
         case TessageRejectedAwaitingPredecessorException rejection:
            return TransportResponse.RejectedAwaitingPredecessor(rejection.GetType().FullName!, rejection.ToString(), rejection.LastAdmittedSequenceNumber);
         case TessageRejectedByInboxException rejection:
            return TransportResponse.Failure(TransportOutcome.RejectedBeforeExecution, rejection);
         case var _ when isCancelledByHandover:
            //todo:compze: Pass the exception as an argument of its own, as the warning below does, once Compze.Internals.Logging.ILogger.Info can take one.
            this.Log().Info($"The endpoint hands over to its successor, and cancelled a request that it was still executing: {execution.Describe(_typeMap)}. Its caller sends it to the successor. It ended with: {exception}");
            return TransportResponse.Stopping;
         default:
            this.Log().Warning(exception, $"Exception serving {execution.Request.Describe(_typeMap)}");
            return TransportResponse.Failure(TransportOutcome.OutcomeUnknown, exception);
      }
   }

   static TransportRequestHandler CreateEndpointDiscoveryQueryHandler(EndpointInformationQueryExecutor executor, ITypeMap typeMap) =>
      (request, _, _) =>
      {
         var queryType = typeMap.GetId(request.PayloadTypeIdString).Type;
         var query = EndpointInformationQuerySerializer.DeserializeQuery(queryType, request.Body);
         var result = executor.ExecuteQuery(query, request.SenderPresence);
         return Task.FromResult(EndpointInformationQuerySerializer.SerializeResult(result));
      };
   public void Dispose()
   {
      _admissionClosed.Dispose();
      _stopCalls.Dispose();
      _handOverTueries.Dispose();
   }
}
