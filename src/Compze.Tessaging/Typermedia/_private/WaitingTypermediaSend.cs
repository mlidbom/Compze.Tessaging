using Compze.Internals.Logging;
using Compze.Tessaging._private.HandlerAvailability;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.Typermedia._private;

sealed class WaitingTypermediaSend
{
   readonly Type _tessageType;
   readonly ITypermediaRouteWait _routeWait;
   readonly RemoteCallLifetime _call;
   readonly ConnectionLog _log;

   internal WaitingTypermediaSend(Type tessageType, ITypermediaRouteWait routeWait, RemoteCallLifetime call, ConnectionLog log)
   {
      _tessageType = tessageType;
      _routeWait = routeWait;
      _call = call;
      _log = log;
   }

   internal Task<TResult> SendTommandAsync<TResult>(Func<EndpointAddress, Task<TResult>> send) => SendUntilAcceptedAsync(send);

   internal TResult SendTommand<TResult>(Func<EndpointAddress, TResult> send) => SendUntilAccepted(send);

   internal async Task<TResult> SendTueryAsync<TResult>(Func<EndpointAddress, Task<TResult>> send)
   {
      try { return await SendUntilAcceptedAsync(send).caf(); }
      catch(PeerExchangeFailedException failure) when(failure.IsConnectionLost) { return await RetryAfterLostConnectionAsync(send, connectionLoss: failure).caf(); }
   }

   internal TResult SendTuery<TResult>(Func<EndpointAddress, TResult> send)
   {
      try { return SendUntilAccepted(send); }
      catch(PeerExchangeFailedException failure) when(failure.IsConnectionLost) { return RetryAfterLostConnection(send, connectionLoss: failure); }
   }

   async Task<TResult> RetryAfterLostConnectionAsync<TResult>(Func<EndpointAddress, Task<TResult>> send, PeerExchangeFailedException connectionLoss)
   {
      PrepareRetry(connectionLoss);
      try { return await SendUntilAcceptedAsync(send).caf(); }
      catch(Exception failure) when(FindUnknownOutcomeException(connectionLoss, failure) is {} unknownOutcome) { throw unknownOutcome; }
   }

   TResult RetryAfterLostConnection<TResult>(Func<EndpointAddress, TResult> send, PeerExchangeFailedException connectionLoss)
   {
      PrepareRetry(connectionLoss);
      try { return SendUntilAccepted(send); }
      catch(Exception failure) when(FindUnknownOutcomeException(connectionLoss, failure) is {} unknownOutcome) { throw unknownOutcome; }
   }

   async Task<TResult> SendUntilAcceptedAsync<TResult>(Func<EndpointAddress, Task<TResult>> send)
   {
      while(true)
      {
         var route = await _routeWait.AwaitRouteAsync(_call.Token).caf();
         try { return await send(route.Address).caf(); }
         catch(PeerExchangeFailedException rejection) when(rejection.IsPeerStopping) { _routeWait.CloseRoute(route, rejection); }
         catch(PeerExchangeFailedException failure) when(failure.IsPeerUnreachable) { _routeWait.SuspendRoute(route, failure); }
      }
   }

   TResult SendUntilAccepted<TResult>(Func<EndpointAddress, TResult> send)
   {
      while(true)
      {
         var route = _routeWait.AwaitRoute(_call.Token);
         try { return send(route.Address); }
         catch(PeerExchangeFailedException rejection) when(rejection.IsPeerStopping) { _routeWait.CloseRoute(route, rejection); }
         catch(PeerExchangeFailedException failure) when(failure.IsPeerUnreachable) { _routeWait.SuspendRoute(route, failure); }
      }
   }

   void PrepareRetry(PeerExchangeFailedException connectionLoss)
   {
      _log.Report(this.Log(), $"{connectionLoss.Message} A tuery only reads, so {_tessageType.FullName} is to be asked once more.");
      _routeWait.ResumeAfterLostConnection(connectionLoss);
   }

   Exception? FindUnknownOutcomeException(PeerExchangeFailedException connectionLoss, Exception failure) => failure switch
   {
      OperationCanceledException cancellation when _call.IsCallCancellation(cancellation)               => new RemoteCallCanceledException(mayHaveExecuted: true, _call.Token),
      PeerExchangeFailedException { CallerException: TessageNotExecutedException notExecutedException } => CreateUnknownOutcomeException(connectionLoss, notExecutedException),
      TessageNotExecutedException notExecutedException                                                  => CreateUnknownOutcomeException(connectionLoss, notExecutedException),
      _                                                                                                 => null
   };

   static TessageOutcomeUnknownException CreateUnknownOutcomeException(PeerExchangeFailedException connectionLoss, TessageNotExecutedException notExecutedException) =>
      new($"{connectionLoss.Message} The tuery was then to be asked again, which failed: {notExecutedException.Message}", notExecutedException);
}
