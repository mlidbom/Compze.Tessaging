using System.Threading.Channels;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints._private;
using Compze.Tessaging._internal.SystemBX.TransactionsBX;
using Compze.Threading;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.TessageBus._private.BestEffortDelivery;

sealed class SubscriptionNotificationHandlers : IDisposable
{
   readonly CancellationTokenSource _stopping = new();
   readonly Dictionary<EndpointId, Publisher> _publishers;
   readonly EndpointInstance _instance;
   internal IReadOnlyCollection<EndpointId> Publishers => _publishers.Keys;

   internal SubscriptionNotificationHandlers(ILookup<EndpointId, Func<IScopeResolver, CancellationToken, Task>> registrations, IScopeFactory scopes, EndpointInstance instance, SubscriptionNotificationRetry retry)
   {
      _instance = instance;
      _publishers = registrations.ToDictionary(it => it.Key, it => new Publisher([..it.Select(handler => new Handler(scopes, handler, retry, _stopping.Token))]));
   }

   internal bool HasHandlersFor(EndpointId publisher) => _publishers.ContainsKey(publisher);
   internal bool HasConfirmationFrom(EndpointId publisher, Guid instance) => _publishers[publisher].HasConfirmationFrom(instance);

   internal bool CanAccept(DeliveryStartedOrResumedNotice notice) =>
      notice.SubscriberInstance == _instance.Id && !_stopping.IsCancellationRequested && _publishers.ContainsKey(notice.Publisher);

   internal void Accept(DeliveryStartedOrResumedNotice notice)
   {
      if(!_stopping.IsCancellationRequested) _publishers[notice.Publisher].Accept(notice);
   }

   internal void RequestHandlersFor(EndpointId publisher)
   {
      if(!_stopping.IsCancellationRequested && _publishers.TryGetValue(publisher, out var publisherHandlers)) publisherHandlers.RequestAllHandlers();
   }

   internal async Task StopAsync()
   {
      await _stopping.CancelAsync().caf();
      await Task.WhenAll(_publishers.Values.SelectMany(it => it.Handlers).Select(it => it.Stopped)).caf();
   }

   public void Dispose() => _stopping.Dispose();

   sealed class Publisher(Handler[] handlers)
   {
      readonly IMonitor _monitor = IMonitor.New();
      internal Handler[] Handlers { get; } = handlers;
      DeliveryStartedOrResumedNotice? _latest;

      internal bool HasConfirmationFrom(Guid instance) => _monitor.Locked(() => _latest?.PublisherInstance == instance);

      internal void Accept(DeliveryStartedOrResumedNotice notice) => _monitor.Locked(() =>
      {
         if(_latest?.PublisherInstance == notice.PublisherInstance && _latest.Attachment == notice.Attachment && _latest.Number >= notice.Number) return;
         _latest = notice;
         RequestAllHandlers();
      });

      internal void RequestAllHandlers()
      {
         foreach(var handler in Handlers) handler.Request();
      }
   }

   sealed class Handler
   {
      readonly Channel<bool> _pending = Channel.CreateBounded<bool>(1);
      readonly Func<IScopeResolver, CancellationToken, Task> _handler;
      readonly IScopeFactory _scopes;
      readonly SubscriptionNotificationRetry _retry;
      readonly CancellationToken _stopping;
      readonly IDeduplicatingFailureReporter _invocationFailures;

      internal Handler(IScopeFactory scopes, Func<IScopeResolver, CancellationToken, Task> handler, SubscriptionNotificationRetry retry, CancellationToken stopping)
      {
         _scopes = scopes;
         _retry = retry;
         _handler = handler;
         _stopping = stopping;
         _invocationFailures = IDeduplicatingFailureReporter.New(
            onFailure: failure => this.Log().Error(failure, "A best-effort subscription notification handler failed. Its invocation will be retried, and the log reports again only a failure that differs, and the invocation that succeeds."),
            onRecovery: () => this.Log().Info("A best-effort subscription notification handler that failed succeeds again."));
         Stopped = Task.RunOutsideTransactionScopeAsync(RunAsync);
      }

      internal Task Stopped { get; }
      internal void Request() => _pending.Writer.TryWrite(true);

      async Task RunAsync()
      {
         try
         {
            var failures = 0;
            while(await _pending.Reader.WaitToReadAsync(_stopping).caf())
            {
               _stopping.ThrowIfCancellationRequested();
               _pending.Reader.TryRead(out _);
               try
               {
                  await _scopes.ExecuteInIsolatedScopeAsync(scope => _handler(scope, _stopping)).caf();
                  failures = 0;
                  _invocationFailures.ReportSuccess();
               }
               catch(OperationCanceledException) when(_stopping.IsCancellationRequested) { return; }
               catch(Exception failure) when(!_stopping.IsCancellationRequested)
               {
                  _invocationFailures.Report(failure);
                  Request();
                  await _retry.DelayAsync(failures++, _stopping).caf();
               }
               //The stop cancelled the handler, but the handler threw another exception, such as when its call to another
               //endpoint stopped waiting. The endpoint's next start runs the handler again.
               catch(Exception failure) when(_stopping.IsCancellationRequested)
               {
                  _invocationFailures.Report(failure);
                  return;
               }
            }
         }
         catch(OperationCanceledException) when(_stopping.IsCancellationRequested) {}
      }
   }
}
