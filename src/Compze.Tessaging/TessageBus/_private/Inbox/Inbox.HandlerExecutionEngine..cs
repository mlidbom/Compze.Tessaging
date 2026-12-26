using System.Transactions;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Tessaging.Administration._private.Tevents;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.Engine._private;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.Transport;
using Compze.Threading.Tasks;

namespace Compze.Tessaging.TessageBus._private.Inbox;

partial class Inbox
{
   // ReSharper disable once ArrangeTypeMemberModifiers Resharper is confused. If I remove Internal my code stops compiling.
   internal partial class HandlerExecutionEngine(
      ITessagesInFlightTracker tessagesInFlightTracker,
      TessageHandlerExecutor executor,
      TessageHandlerMap handlerMap,
      OrderingPartitioner orderingPartitioner,
      IScopeFactory scopeFactory,
      ITessageStorage storage,
      ITaskRunner taskRunner,
      RetryPolicy retryPolicy,
      AdministrationTeventDispatcher administrationTevents,
      EndpointId endpointId, InboxClock clock) : IAsyncDisposable
   {
      Task? _dispatchLoop;
      bool _disposed;

      readonly Coordinator _coordinator = new(tessagesInFlightTracker, taskRunner, storage, scopeFactory, executor, handlerMap, orderingPartitioner, retryPolicy, administrationTevents, endpointId, clock);
      readonly ITaskRunner _taskRunner = taskRunner;

      internal void Enqueue(TransportTessage.Incoming transportTessage, EndpointId sender, HandlingFailureHistory failureHistory)
      {
         this.Log().Debug($"Enqueueing {transportTessage.TessageTypeEnum} tessage {transportTessage.TessageId}");
         _coordinator.EnqueueTessageTask(transportTessage, sender, failureHistory);
      }

      ///<summary>Does not call <paramref name="retry"/> if the tessage is already queued or executing.</summary>
      internal Task RetryExclusivelyAsync(TessageId tessageId, Func<CancellationToken, Task> retry, CancellationToken cancellationToken) => _coordinator.RetryExclusivelyAsync(tessageId, retry, cancellationToken);

      internal void EnqueueRetried(TransportTessage.Incoming transportTessage, EndpointId sender, HandlingFailureHistory failureHistory) => _coordinator.EnqueueRetriedTessageTask(transportTessage, sender, failureHistory);

      internal void OpenSelfSendAdmission() => _coordinator.OpenSelfSendAdmission();

      internal void StartHandling() => _coordinator.StartHandling();

      internal void TakeOffline(OrderingPartitionId partition) => _coordinator.TakeOffline(partition);

      internal void BringOnline(OrderingPartitionId partition) => _coordinator.BringOnline(partition);

      internal Coordinator.SelfSendAdmission StartSelfSendAdmission(string tessageDescription, Transaction senderTransaction) =>
         _coordinator.StartSelfSendAdmission(tessageDescription, senderTransaction);

      internal Task CloseSelfSendAdmissionAsync(Action<IReadOnlyList<string>> reportPendingUnitsOfWork) => _coordinator.CloseSelfSendAdmissionAsync(reportPendingUnitsOfWork);

      internal Task DrainAndStopHandlingAsync(CancellationToken cancellationToken) => _coordinator.DrainAndStopAsync(cancellationToken);

      internal CancellationTokenRegistration RegisterHandlingStopOnCancellation(CancellationToken cancellationToken) => _coordinator.RegisterHandlingStopOnCancellation(cancellationToken);

      void RunDispatchLoop()
      {
         try
         {
            while(true)
            {
               var task = _coordinator.AwaitNextDispatch();
               task.Execute();
            }
         }
         catch(OperationCanceledException) when(_coordinator.IsStopping) {}
         catch(ObjectDisposedException) when(_coordinator.IsStopping) {}
      }

      internal Task OpenTommandRunnerAsync(CancellationToken stopping) => _coordinator.OpenTommandRunnerAsync(stopping);
      internal Task CloseTommandRunnerAfterWorkEndedAsync() => _coordinator.CloseTommandRunnerAfterWorkEndedAsync();

      internal void Start()
      {
         this.Log().Info("Starting");
         _coordinator.StartClock();
         _dispatchLoop = _taskRunner.RunOnNamedThreadAsync(
            nameof(RunDispatchLoop),
            RunDispatchLoop,
            ThreadPriority.AboveNormal);
      }

      public async ValueTask DisposeAsync()
      {
         if(_disposed) return;
         _disposed = true;

         await _coordinator.StopAsync().caf();
         //The endpoint's stop already rejected new admissions, unless it failed before it could.
         await _coordinator.CloseSelfSendAdmissionAsync(static _ => {}).caf();
         if(_dispatchLoop != null)
         {
            this.Log().Info("Stopping");
            await _dispatchLoop.WaitAsync(5.Seconds()).caf();
            _dispatchLoop = null;
            this.Log().Info("Stopped");
         }
         _coordinator.Dispose();
      }
   }
}
