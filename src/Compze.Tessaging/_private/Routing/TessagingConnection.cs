using Compze.Internals.Contracts;
using Compze.Internals.Logging;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Threading.Tasks;

namespace Compze.Tessaging._private.Routing;

partial class TessagingConnection : EndpointConnection, ITessagingInboxConnection, IAsyncDisposable
{
   internal override bool RequiresRediscovery() => _bestEffortStream.ConsumeRediscoveryRequest() || base.RequiresRediscovery();

   internal override bool HasFailedToReachProcess => base.HasFailedToReachProcess || _bestEffortStream.HasFailedToReachPeer || _exactlyOnceStream?.HasFailedToReachPeer == true;

   readonly ITessagesInFlightTracker _tessagesInFlightTracker;
   readonly ITransportMessagePoster _transportMessagePoster;
   readonly IEndpointInformationQueryTransport _endpointDiscoveryQueryTransport;
   readonly ITaskRunner _taskRunner;

   readonly ExactlyOnceDeliveryStream? _exactlyOnceStream;
   readonly BestEffortDeliveryStream _bestEffortStream;
   readonly CancellationTokenSource _cancellationSource = new();
   bool _deliveryRunning;
   bool _isInstalling;

   internal TessagingConnection(ITessagesInFlightTracker tessagesInFlightTracker,
                                EndpointAddress remoteAddress,
                                EndpointInformation endpointInformation,
                                ITransportMessagePoster transportMessagePoster,
                                IEndpointInformationQueryTransport endpointDiscoveryQueryTransport,
                                BestEffortDeliveryStream.Factory bestEffortStreamFactory,
                                ExactlyOnceDeliveryStream.Factory? exactlyOnceStreamFactory,
                                ITaskRunner taskRunner) : base(remoteAddress, endpointInformation)
   {
      _tessagesInFlightTracker = tessagesInFlightTracker;
      _transportMessagePoster = transportMessagePoster;
      _endpointDiscoveryQueryTransport = endpointDiscoveryQueryTransport;
      _taskRunner = taskRunner;

      //Which delivery streams a connection carries mirrors which delivery machinery the endpoint wires: the best-effort stream -
      //draining the peer's queue in the endpoint's best-effort delivery wiring - is intrinsic to every connection, while the
      //exactly-once stream exists exactly when the outbox's wiring granted the router the factory carrying the storage that backs it.
      _bestEffortStream = bestEffortStreamFactory.Create(this);
      _exactlyOnceStream = exactlyOnceStreamFactory?.Create(this);
   }

   internal void EnqueueForExactlyOnceDelivery(TransportTessage.Outgoing tessage)
   {
      State.Assert(_exactlyOnceStream is not null, () => "A tessage was enqueued for exactly-once delivery on a connection that has no exactly-once delivery stream. The connections of an endpoint have such a stream only if the endpoint has an outbox, and this endpoint has none.");

      _exactlyOnceStream!.Enqueue([tessage]);
   }

   internal void ReportInstallationStarted()
   {
      State.Assert(!Interlocked.Exchange(ref _isInstalling, true), () => "The installation of this connection has already started. A connection can be installed only once.");
      _tessagesInFlightTracker.ConnectionInstallationStarted(EndpointInformation.Id);
   }

   void ReportInstallationFinished()
   {
      if(Interlocked.Exchange(ref _isInstalling, false)) _tessagesInFlightTracker.ConnectionInstallationFinished(EndpointInformation.Id);
   }

   public void StartDelivery()
   {
      _deliveryRunning = true;
      _bestEffortStream.Start();
      _exactlyOnceStream?.Start();
      ReportInstallationFinished();
   }

   public void RequestDeliveryStop()
   {
      if(!_deliveryRunning) return;

      _deliveryRunning = false;
      this.Log().Info($"Stopping delivery to endpoint {EndpointInformation.Id}...");
      //Before the cancellation, and before the loops are joined: this connection stops being the peer's delivery path here, so
      //here is where its queue must stop accepting - not whenever the send loop's thread gets round to noticing it was cancelled.
      _bestEffortStream.DetachFromPeerQueue();
      _cancellationSource.Cancel();
   }

   public async Task AwaitDeliveryStoppedAsync() =>
      await Task.WhenAll(_exactlyOnceStream?.AwaitSendLoopTerminationAsync() ?? Task.CompletedTask, _bestEffortStream.AwaitSendLoopTerminationAsync()).caf();

   internal async Task RetireAsync(FatalFailures fatalFailures)
   {
      var retiring = DisposeAsync().AsTask();
      try { await retiring.WaitAsync(TimeSpan.FromSeconds(5)).caf(); }
      catch(TimeoutException) when(!retiring.IsCompleted)
      {
         fatalFailures.Report(new TimeoutException($"Delivery to retired endpoint {EndpointInformation.Id} is still running after five seconds."));
         //StopDeliveryAsync joins this reconciliation pass. A fatal timeout must not orphan the retired writer.
         await retiring.caf();
      }
   }

   public async ValueTask DisposeAsync()
   {
      ReportInstallationFinished();
      RequestDeliveryStop();
      await AwaitDeliveryStoppedAsync().caf();
      _cancellationSource.Dispose();
      _exactlyOnceStream?.Dispose();
   }
}
