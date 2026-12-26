using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Engine._private;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._private.Transport;

namespace Compze.Tessaging.TessageBus._private.TessageHandling.Dispatching;

class BestEffortTeventDirectDispatcher
{
   public static void RegisterWith(IComponentRegistrar registrar)
      => registrar.Register(Singleton.For<BestEffortTeventDirectDispatcher>()
                                     .CreatedBy((TessageHandlerExecutor executor, TeventObservationDispatcher observationDispatcher, IBackgroundExceptionReporter exceptionReporter, FatalFailures fatalFailures, EndpointConfiguration configuration)
                                                   => new BestEffortTeventDirectDispatcher(executor, observationDispatcher, exceptionReporter, fatalFailures, configuration.Id)));

   readonly TessageHandlerExecutor _executor;
   readonly TeventObservationDispatcher _observationDispatcher;
   readonly IBackgroundExceptionReporter _exceptionReporter;
   readonly FatalFailures _fatalFailures;
   readonly EndpointId _endpointId;

   BestEffortTeventDirectDispatcher(TessageHandlerExecutor executor, TeventObservationDispatcher observationDispatcher, IBackgroundExceptionReporter exceptionReporter, FatalFailures fatalFailures, EndpointId endpointId)
   {
      _executor = executor;
      _observationDispatcher = observationDispatcher;
      _exceptionReporter = exceptionReporter;
      _fatalFailures = fatalFailures;
      _endpointId = endpointId;
   }

   public async Task DispatchAsync(TransportTessage.Incoming transportTessage, CancellationToken endpointForcedStop)
   {
      this.Log().Debug($"Direct-dispatching {transportTessage.TessageTypeEnum} tessage {transportTessage.TessageId}");
      var wrappedTevent = DeserializeAndQueueForObservers(transportTessage);
      await ExecuteHandlersAsync(wrappedTevent, endpointForcedStop).caf();
   }

   IPublisherTevent<ITevent> DeserializeAndQueueForObservers(TransportTessage.Incoming transportTessage)
   {
      try
      {
         //todo: review: Why would we need to call wrapped here? We should never have anything unwrapped on the protocol, right?
         //The whole wrapped tevent travels the wire, so a received tevent arrives already wrapped; Wrapped normalizes and passes it through unchanged.
         var wrappedTevent = PublisherTevent.WrapIfNeeded((ITevent)transportTessage.GetOrDeserializeTessage());
         //The publisher has already committed an arriving best-effort tevent. So it is enqueued for this endpoint's observers at
         //once, before the handlers run in their transaction. The observers run on other threads, and each observes its tevents
         //in order.
         _observationDispatcher.QueueForObservers(wrappedTevent);
         return wrappedTevent;
      }
      catch(Exception failure)
      {
         _fatalFailures.Report(new InvalidOperationException($"Endpoint {_endpointId} could not prepare best-effort tevent {transportTessage.TessageId} of type {transportTessage.TessageTypeId.Type.FullName} for dispatch.", failure));
         throw;
      }
   }

   async Task ExecuteHandlersAsync(IPublisherTevent<ITevent> wrappedTevent, CancellationToken endpointForcedStop)
   {
      try
      {
         await _executor.ExecuteTeventHandlersInOwnUnitOfWorkAsync(wrappedTevent, endpointForcedStop).caf();
      }
      catch(OperationCanceledException cancelled) when(endpointForcedStop.IsCancellationRequested && cancelled.CancellationToken == endpointForcedStop)
      {
         //The forced stop cancelled the handling. Best-effort delivery stores nothing, so there is no retry.
      }
#pragma warning disable CA1031 //The best-effort tier stores nothing that could be retried, so the failure is reported and the tevent is lost. The failure is not returned to the sender: its delivery has succeeded, and it has stored nothing that it could deliver again.
      catch(Exception exception)
#pragma warning restore CA1031
      {
         _exceptionReporter.ReportException(exception);
      }
   }
}
