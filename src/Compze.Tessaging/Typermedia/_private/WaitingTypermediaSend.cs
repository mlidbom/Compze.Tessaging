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

   internal Task<TResult> SendTommandAsync<TResult>(Func<EndpointAddress, Task<TResult>> send) => SendUntilTakenAsync(send);

   internal TResult SendTommand<TResult>(Func<EndpointAddress, TResult> send) => SendUntilTaken(send);

   internal async Task<TResult> SendTueryAsync<TResult>(Func<EndpointAddress, Task<TResult>> send)
   {
      try { return await SendUntilTakenAsync(send).caf(); }
      catch(PeerExchangeFailedException failure) when(failure.IsConnectionLost) { return await AskAgainAsync(send, lostConnection: failure).caf(); }
   }

   internal TResult SendTuery<TResult>(Func<EndpointAddress, TResult> send)
   {
      try { return SendUntilTaken(send); }
      catch(PeerExchangeFailedException failure) when(failure.IsConnectionLost) { return AskAgain(send, lostConnection: failure); }
   }

   async Task<TResult> AskAgainAsync<TResult>(Func<EndpointAddress, Task<TResult>> send, PeerExchangeFailedException lostConnection)
   {
      PrepareToAskAgain(lostConnection);
      try { return await SendUntilTakenAsync(send).caf(); }
      catch(Exception failure) when(FindUnknownOutcome(lostConnection, failure) is {} unknownOutcome) { throw unknownOutcome; }
   }

   TResult AskAgain<TResult>(Func<EndpointAddress, TResult> send, PeerExchangeFailedException lostConnection)
   {
      PrepareToAskAgain(lostConnection);
      try { return SendUntilTaken(send); }
      catch(Exception failure) when(FindUnknownOutcome(lostConnection, failure) is {} unknownOutcome) { throw unknownOutcome; }
   }

   async Task<TResult> SendUntilTakenAsync<TResult>(Func<EndpointAddress, Task<TResult>> send)
   {
      while(true)
      {
         var route = await _routeWait.AwaitRouteAsync(_call.Token).caf();
         try { return await send(route.Address).caf(); }
         catch(PeerExchangeFailedException rejection) when(rejection.IsPeerStopping) { _routeWait.CloseRoute(route, rejection); }
         catch(PeerExchangeFailedException failure) when(failure.IsPeerUnreachable) { _routeWait.SuspendRoute(route, failure); }
      }
   }

   TResult SendUntilTaken<TResult>(Func<EndpointAddress, TResult> send)
   {
      while(true)
      {
         var route = _routeWait.AwaitRoute(_call.Token);
         try { return send(route.Address); }
         catch(PeerExchangeFailedException rejection) when(rejection.IsPeerStopping) { _routeWait.CloseRoute(route, rejection); }
         catch(PeerExchangeFailedException failure) when(failure.IsPeerUnreachable) { _routeWait.SuspendRoute(route, failure); }
      }
   }

   void PrepareToAskAgain(PeerExchangeFailedException lostConnection)
   {
      _log.Report(this.Log(), $"{lostConnection.Message} A tuery only reads, so {_tessageType.FullName} is to be asked once more.");
      _routeWait.ResumeAfterLostConnection(lostConnection);
   }

   Exception? FindUnknownOutcome(PeerExchangeFailedException lostConnection, Exception failure) => failure switch
   {
      OperationCanceledException cancellation when _call.IsCallCancellation(cancellation)      => new RemoteCallCanceledException(mayHaveExecuted: true, _call.Token),
      PeerExchangeFailedException { CallerException: TessageNotExecutedException notExecuted } => CreateUnknownOutcomeException(lostConnection, notExecuted),
      TessageNotExecutedException notExecuted                                                  => CreateUnknownOutcomeException(lostConnection, notExecuted),
      _                                                                                        => null
   };

   static TessageOutcomeUnknownException CreateUnknownOutcomeException(PeerExchangeFailedException lostConnection, TessageNotExecutedException notExecuted) =>
      new($"{lostConnection.Message} The tuery was then to be asked again, which failed: {notExecuted.Message}", notExecuted);
}
