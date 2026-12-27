using Compze.Internals.Contracts;
using Compze.Internals.Logging;
using Compze.Internals.TransactionsBX;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Engine._private;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging.TessageTypes;
using Compze.Threading.ResourceAccess;

namespace Compze.Tessaging.TessageBus._private.Inbox;

partial class Inbox
{
   sealed class IncomingTessageRegistration
   {
      readonly ITessageStorage _storage;
      readonly TeventObservationDispatcher _observationDispatcher;
      readonly HandlerExecutionEngine _handlerExecutionEngine;
      readonly FatalFailures _fatalFailures;
      readonly EndpointConfiguration _endpoint;
      readonly SenderRegistrations _senderRegistrations = new();
      TessageRegistrationFailedException? _failedRegistration;

      internal IncomingTessageRegistration(ITessageStorage storage, TeventObservationDispatcher observationDispatcher, HandlerExecutionEngine handlerExecutionEngine, FatalFailures fatalFailures, EndpointConfiguration endpoint)
      {
         _storage = storage;
         _observationDispatcher = observationDispatcher;
         _handlerExecutionEngine = handlerExecutionEngine;
         _fatalFailures = fatalFailures;
         _endpoint = endpoint;
      }

      internal Task RegisterAsync(IReadOnlyList<TransportTessage.Incoming> tessages) =>
         _senderRegistrations.RunExclusivelyForSenderAsync(GetSender(tessages), () => RegisterSenderBatchAsync(tessages));

      static EndpointId GetSender(IReadOnlyList<TransportTessage.Incoming> tessages)
      {
         Argument.Assert(tessages.Count > 0);
         var sender = tessages[0].DeliveryStreamPosition._assert().NotNull().SenderEndpointId;
         Argument.Assert(tessages.All(it => it.DeliveryStreamPosition._assert().NotNull().SenderEndpointId == sender),
                         () => "All tessages that are registered together must belong to one sender's delivery stream.");
         return sender;
      }

      async Task RegisterSenderBatchAsync(IReadOnlyList<TransportTessage.Incoming> tessages)
      {
         if(Volatile.Read(ref _failedRegistration) is {} failedRegistration) throw new TessageRejectedAfterFailedRegistrationException(tessages[0], failedRegistration);

         State.Assert(tessages.All(it => it.TessageTypeId.Type != typeof(ScheduledTeventPublication)),
                      () => "Only the publishing endpoint can schedule a tevent in its own inbox.");
         this.Log().Debug($"Receiving {tessages.Count} tessage(s), the first {tessages[0].TessageId}");
         var registration = await RegisterInStorageAsync(tessages).caf();
         if(registration.RejectedAt is {} mark) throw new TessageRejectedAwaitingPredecessorException(tessages[0], mark);

         //Deduplication applies to the observers too: a tessage is enqueued for observation when it is first registered, and
         //never when it is redelivered.
         foreach(var (tessage, observerTevent) in registration.NewTessages) EnqueueForObservationAndHandling(tessage, observerTevent);
      }

      async Task<BatchRegistration> RegisterInStorageAsync(IReadOnlyList<TransportTessage.Incoming> tessages)
      {
         var currentTessage = tessages[0];
         try
         {
            //One transaction, so that the high-water mark's advance and the tessages' rows commit together or not at all. If a
            //body can't be read for the observers, everything is rolled back, and the sender can deliver the tessages again after
            //the receiver has restarted.
            return await TransactionScopeBX.ExecuteAsync(async () =>
            {
               var admission = await _storage.SaveIncomingTessagesAsync(tessages).caf();
               var registration = new BatchRegistration(admission.RejectedAt);
               for(var index = tessages.Count - admission.NewTessages; index < tessages.Count; index++)
               {
                  currentTessage = tessages[index];
                  registration.NewTessages.Add((currentTessage, CreateObserverTevent(currentTessage)));
               }
               return registration;
            }).caf();
         }
#pragma warning disable CA1031 //Any failure to register an arriving tessage is reported here as a fatal failure, which stops the endpoint.
         catch(Exception failure)
#pragma warning restore CA1031
         {
            throw StopRegistering(TessageRegistrationFailedException.CreateForStorageFailure(_endpoint, currentTessage, failure));
         }
      }

      IPublisherTevent<ITevent>? CreateObserverTevent(TransportTessage.Incoming tessage) =>
         tessage.TessageTypeEnum == TransportTessageType.ExactlyOnceTevent && _observationDispatcher.HasMatchingObservers(tessage.TessageTypeId.Type)
            ? PublisherTevent.WrapIfNeeded((ITevent)tessage.GetOrDeserializeTessage())
            : null;

      sealed class BatchRegistration(long? rejectedAt)
      {
         internal long? RejectedAt { get; } = rejectedAt;
         internal List<(TransportTessage.Incoming Tessage, IPublisherTevent<ITevent>? ObserverTevent)> NewTessages { get; } = [];
      }

      void EnqueueForObservationAndHandling(TransportTessage.Incoming tessage, IPublisherTevent<ITevent>? observerTevent)
      {
         try
         {
            if(observerTevent != null) _observationDispatcher.QueueForObservers(observerTevent);

            _handlerExecutionEngine.Enqueue(tessage, tessage.DeliveryStreamPosition._assert().NotNull().SenderEndpointId, HandlingFailureHistory.None);
         }
#pragma warning disable CA1031 //Any failure to register an arriving tessage is reported here as a fatal failure, which stops the endpoint.
         catch(Exception failure)
#pragma warning restore CA1031
         {
            throw StopRegistering(TessageRegistrationFailedException.CreateForPostStorageFailure(_endpoint, tessage, failure));
         }
      }

      TessageRegistrationFailedException StopRegistering(TessageRegistrationFailedException failedRegistration)
      {
         Interlocked.CompareExchange(ref _failedRegistration, failedRegistration, null);
         _fatalFailures.Report(failedRegistration);
         return failedRegistration;
      }

      sealed class SenderRegistrations
      {
         readonly IAwaitableThreadShared<HashSet<EndpointId>> _activeSenders = IAwaitableThreadShared.New(new HashSet<EndpointId>());

         internal async Task RunExclusivelyForSenderAsync(EndpointId sender, Func<Task> registration)
         {
            await _activeSenders.UpdateWhenAsync(it => !it.Contains(sender), it => { it.Add(sender); }).caf();
            try
            {
               await registration().caf();
            }
            finally
            {
               _activeSenders.Update(it => { State.Assert(it.Remove(sender)); });
            }
         }
      }
   }
}
