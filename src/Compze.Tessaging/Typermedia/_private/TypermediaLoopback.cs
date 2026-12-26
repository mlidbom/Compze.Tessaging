using Compze.TypeIdentifiers;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tessaging._private.Transport;
using Compze.Threading.Tasks;
using Compze.Tessaging.Engine._private;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Typermedia._private;

class TypermediaLoopback
{
   public static void RegisterWith(IComponentRegistrar registrar)
      => registrar.Register(Singleton.For<TypermediaLoopback>().CreatedBy(
            (TransportRequestHandlerMap requestHandlers, TypermediaRequestHandlers typermediaRequestHandlers, TessageHandlerMap handlerMap, TypermediaSerializer serializer, ITypeMap typeMap)
               => new TypermediaLoopback(requestHandlers, typermediaRequestHandlers, handlerMap, new TypermediaRequests(serializer, typeMap))));

   readonly TransportRequestHandlerMap _requestHandlers;
   readonly TypermediaRequestHandlers _typermediaRequestHandlers;
   readonly TessageHandlerMap _handlerMap;
   readonly TypermediaRequests _requests;

   TypermediaLoopback(TransportRequestHandlerMap requestHandlers, TypermediaRequestHandlers typermediaRequestHandlers, TessageHandlerMap handlerMap, TypermediaRequests requests)
   {
      _requestHandlers = requestHandlers;
      _typermediaRequestHandlers = typermediaRequestHandlers;
      _handlerMap = handlerMap;
      _requests = requests;
   }

   public async Task<TResult> GetAsync<TResult>(IRemotableTuery<TResult> tuery, RemoteCallLifetime call) where TResult : class
      => _requests.DeserializeResult(tuery, await ExecuteAsync(TransportRequestKind.TypermediaTuery, tuery, call).caf());

   public async Task<TResult> PostAsync<TResult>(IRemotableTypermediaTommand<TResult> tommand, RemoteCallLifetime call) where TResult : class
      => _requests.DeserializeResult(tommand, await ExecuteAsync(TransportRequestKind.TypermediaTommandWithResult, tommand, call).caf());

   public async Task PostAsync(IRemotableTypermediaTommand tommand, RemoteCallLifetime call)
      => await ExecuteAsync(TransportRequestKind.TypermediaVoidTommand, tommand, call).caf();

   public TResult Get<TResult>(IRemotableTuery<TResult> tuery, RemoteCallLifetime call) where TResult : class
   {
      SynchronousCall.Get.AssertSynchronousHandler(tuery.GetType(), _handlerMap.GetRegisteredTueryHandler(tuery.GetType()).IsSynchronous);
      return _requests.DeserializeResult(tuery, Execute(TransportRequestKind.TypermediaTuery, tuery, call));
   }

   public TResult Post<TResult>(IRemotableTypermediaTommand<TResult> tommand, RemoteCallLifetime call) where TResult : class
   {
      SynchronousCall.Post.AssertSynchronousHandler(tommand.GetType(), _handlerMap.IsTypermediaTommandHandlerWithResultSynchronous(tommand.GetType()));
      return _requests.DeserializeResult(tommand, Execute(TransportRequestKind.TypermediaTommandWithResult, tommand, call));
   }

   public void Post(IRemotableTypermediaTommand tommand, RemoteCallLifetime call)
   {
      SynchronousCall.Post.AssertSynchronousHandler(tommand.GetType(), _handlerMap.IsVoidTypermediaTommandHandlerSynchronous(tommand.GetType()));
      Execute(TransportRequestKind.TypermediaVoidTommand, tommand, call);
   }

   string Execute(TransportRequestKind kind, ITypermediaTessage tessage, RemoteCallLifetime call)
   {
      var request = CreateRequest(kind, tessage, call);
      var caller = call.Token;
      var forcedStop = _requestHandlers.ForcedStop;
      var response = _requestHandlers.DispatchLoopback(request, _typermediaRequestHandlers.ExecuteSynchronously, caller);
      //If the call ended early, this throws the same exceptions as an asynchronous call that is cancelled while it waits for the
      //response, after it was submitted.
      if(response.Outcome != TransportOutcome.Success)
      {
         if(caller.IsCancellationRequested) throw new RemoteCallCanceledException(true, caller);
         if(forcedStop.IsCancellationRequested) throw new TessageOutcomeUnknownException("The endpoint's stop was forced after the loopback call had been submitted.");
      }
      return GetEncodedResult(response, request);
   }

   async Task<string> ExecuteAsync(TransportRequestKind kind, ITypermediaTessage tessage, RemoteCallLifetime call)
   {
      var request = CreateRequest(kind, tessage, call);
      var caller = call.Token;
      var forcedStop = _requestHandlers.ForcedStop;
      var responseTask = ServeAsync();
      try
      {
         return await AwaitResponseAsync(responseTask, caller, forcedStop).caf();
      }
      catch(OperationCanceledException) when(caller.IsCancellationRequested)
      {
         //The call was submitted to the same admission gate as a call that arrives through the transport, and the endpoint owns
         //its execution. If the caller abandons the call while the handler is still running, the execution is still observed
         //until it completes.
         _ = ObserveCompletionAsync(responseTask);
         throw new RemoteCallCanceledException(true, caller);
      }
      catch(OperationCanceledException) when(forcedStop.IsCancellationRequested)
      {
         _ = ObserveCompletionAsync(responseTask);
         throw new TessageOutcomeUnknownException("The endpoint's stop was forced after the loopback call had been submitted.");
      }

      async Task<string> ServeAsync()
      {
         TransportResponse response = null!;
         await _requestHandlers.DispatchLoopbackAsync(request, received =>
         {
            response = received;
            return Task.CompletedTask;
         }, caller).caf();
         return GetEncodedResult(response, request);
      }
   }

   TransportRequest CreateRequest(TransportRequestKind kind, ITypermediaTessage tessage, RemoteCallLifetime call)
   {
      var request = _requests.CreateRequest(kind, tessage, call.Budget);
      call.Token.ThrowIfCancellationRequested();
      return request;
   }

   static string GetEncodedResult(TransportResponse response, TransportRequest request)
   {
      var encoded = response.Encode(reply =>
      {
         TransportText.Utf8.GetByteCount(reply.FailureType);
         TransportText.Utf8.GetByteCount(reply.Detail);
         TransportText.Utf8.GetByteCount(reply.FailureMessage ?? "");
         return reply;
      });
      return encoded.GetResult(request, "this endpoint, through its loopback");
   }

   static async Task<string> AwaitResponseAsync(Task<string> responseTask, CancellationToken caller, CancellationToken forcedStop)
   {
      using var wait = CancellationTokenSource.CreateLinkedTokenSource(caller, forcedStop);
      return await responseTask.WaitAsync(wait.Token).caf();
   }

   static async Task ObserveCompletionAsync(Task completed) => await completed.caf(ConfigureAwaitOptions.SuppressThrowing);
}
