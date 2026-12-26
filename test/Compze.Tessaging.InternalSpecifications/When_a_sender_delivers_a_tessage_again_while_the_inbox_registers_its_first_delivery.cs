using System.Collections.Concurrent;
using System.Transactions;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.Administration._private.Tevents;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Engine.HandlerRegistration;
using Compze.Tessaging.Engine._private;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageBus._private;
using Compze.Tessaging.TessageBus._private.Inbox;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._internal.Transport;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.TessagesInFlight;
using Compze.Tessaging._private.Transport;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;
using Compze.TypeIdentifiers;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications;

public abstract class When_a_sender_delivers_a_tessage_again_while_the_inbox_registers_its_first_delivery : UniversalTestBase
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(15);

   static readonly TimeSpan RedeliveryAcknowledgementTimeout = TimeSpan.FromMilliseconds(100);

   readonly IThreadGate _firstAdmissionCommitGate = IThreadGate.NewClosed(WaitTimeout.Seconds(30), "FirstAdmissionCommit");
   readonly EndpointId _sender = new(Guid.NewGuid());
   private protected readonly Receiver ReceivingEndpoint = new();
   TestingEndpointHost? _host;
   AdministrationTeventDispatcher? _administration;
   Inbox? _inbox;
   Inbox.HandlerExecutionEngine? _engine;
   ITypeMap _typeMap = null!;
   TessagingSerializer _serializer = null!;

   protected bool WasRedeliveryAcknowledgedDuringFirstDelivery { get; private set; }
   protected TessageId FirstId { get; private set; } = null!;
   protected TessageId SuccessorId { get; private set; } = null!;

   private protected abstract (ITessage OutgoingTessage, TessageId Id) CreateStreamTessage();

   protected override async Task InitializeAsyncInternal()
   {
      var (first, firstId) = CreateStreamTessage();
      var (successor, successorId) = CreateStreamTessage();
      (FirstId, SuccessorId) = (firstId, successorId);
      await OpenReceiverInboxAsync();

      //Runs on another thread. The first delivery may run synchronously up to its commit, and for an observed tevent the gate
      //then blocks the thread that it runs on. This thread must not be blocked, because it waits below for the delivery to reach
      //the gate.
      var firstDelivery = Task.Run(() => DeliverAsync(first, firstId, sequenceNumber: 1));
      await _firstAdmissionCommitGate.AwaitQueueLengthEqualToAsync(1);
      //Once the inbox has confirmed that it already has the tessage, the sender delivers the next one.
      var redeliveryAndSuccessor = Task.Run(async () =>
      {
         await DeliverAsync(first, firstId, sequenceNumber: 1);
         await DeliverAsync(successor, successorId, sequenceNumber: 2);
      });
      try { WasRedeliveryAcknowledgedDuringFirstDelivery = await redeliveryAndSuccessor.TryAwaitCompletionWithinAsync(RedeliveryAcknowledgementTimeout); }
      finally { _firstAdmissionCommitGate.Open(); }

      await Task.WhenAll(firstDelivery, redeliveryAndSuccessor).WaitAsync(TestTimeout);
      await ReceivingEndpoint.BothTessagesHandled.Task.WaitAsync(TestTimeout);
   }

   protected override async Task DisposeAsyncInternal()
   {
      _firstAdmissionCommitGate.Open();
      if(_administration != null) await _administration.StopAsync();
      if(_inbox != null) await _inbox.DisposeAsync();
      if(_engine != null) await _engine.DisposeAsync();
      if(_host != null) await _host.DisposeAsync();
   }

   async Task OpenReceiverInboxAsync()
   {
      _host = MatrixEndpointHost.Create();
      var resolver = _host.RegisterEndpoint(ReceivingEndpoint).ServiceLocator;
      _typeMap = resolver.Resolve<ITypeMap>();
      _serializer = resolver.Resolve<TessagingSerializer>();
      _administration = resolver.Resolve<AdministrationTeventDispatcher>();
      var runner = resolver.Resolve<ITaskRunner>();
      var storage = new FirstDeliveryCommitGateStorage(resolver.Resolve<Inbox.ITessageStorage>(), FirstId, _firstAdmissionCommitGate);
      _engine = new Inbox.HandlerExecutionEngine(new NullOpTessagesInFlightTracker(), resolver.Resolve<TessageHandlerExecutor>(),
         resolver.Resolve<TessageHandlerMap>(), resolver.Resolve<OrderingPartitioner>(), resolver.Resolve<IScopeFactory>(), storage, runner,
         resolver.Resolve<RetryPolicy>(), _administration, Receiver.Id, resolver.Resolve<InboxClock>());
      _inbox = new Inbox(_engine, storage, resolver.Resolve<TeventObservationDispatcher>(), _administration, runner, _typeMap, _serializer,
         resolver.Resolve<FatalFailures>(), resolver.Resolve<EndpointConfiguration>());
      await _inbox.OpenAsync(CancellationToken.None);
      _inbox.Recover(await _inbox.GetUnhandledTessagesAsync(CancellationToken.None));
      _inbox.StartHandling();
   }

   Task DeliverAsync(ITessage tessage, TessageId id, long sequenceNumber)
   {
      var outgoing = TransportTessage.Outgoing.Create(tessage, id, _typeMap, _serializer);
      return _inbox!.ReceiveAsync([new TransportTessage.Incoming(outgoing.Body, outgoing.Type.CanonicalString, id, _typeMap, _serializer,
                                                                 new DeliveryStreamPosition(_sender, sequenceNumber, predecessorSequenceNumber: sequenceNumber - 1))]);
   }

   public class of_an_exactly_once_tommand : When_a_sender_delivers_a_tessage_again_while_the_inbox_registers_its_first_delivery
   {
      private protected override (ITessage OutgoingTessage, TessageId Id) CreateStreamTessage()
      {
         var tommand = new OrderedTommand();
         return (tommand, tommand.Id);
      }

      [PCT] public void the_redelivery_is_not_acknowledged_while_the_first_delivery_is_held() => WasRedeliveryAcknowledgedDuringFirstDelivery.Must().BeFalse();
      [PCT] public void the_receiver_handles_the_tommand_once_and_before_its_successor() => ReceivingEndpoint.Handled.Must().SequenceEqual([FirstId, SuccessorId]);
   }

   public class of_an_exactly_once_tevent_the_receiver_observes : When_a_sender_delivers_a_tessage_again_while_the_inbox_registers_its_first_delivery
   {
      private protected override (ITessage OutgoingTessage, TessageId Id) CreateStreamTessage()
      {
         var tevent = new OrderedTevent();
         return (PublisherTevent.WrapTevent(tevent), tevent.Id);
      }

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await ReceivingEndpoint.BothTessagesObserved.Task.WaitAsync(TestTimeout);
      }

      [PCT] public void the_redelivery_is_not_acknowledged_while_the_first_delivery_is_held() => WasRedeliveryAcknowledgedDuringFirstDelivery.Must().BeFalse();
      [PCT] public void the_receiver_handles_the_tevent_once_and_before_its_successor() => ReceivingEndpoint.Handled.Must().SequenceEqual([FirstId, SuccessorId]);
      [PCT] public void the_receiver_observes_the_tevent_once_and_before_its_successor() => ReceivingEndpoint.Observed.Must().SequenceEqual([FirstId, SuccessorId]);
   }

   sealed class FirstDeliveryCommitGateStorage : Inbox.ITessageStorage
   {
      readonly Inbox.ITessageStorage _inner;
      readonly TessageId _gatedTessageId;
      readonly IThreadGate _gate;
      int _gatedTessageDeliveryCount;

      internal FirstDeliveryCommitGateStorage(Inbox.ITessageStorage inner, TessageId gatedTessageId, IThreadGate gate)
      {
         _inner = inner;
         _gatedTessageId = gatedTessageId;
         _gate = gate;
      }

      public async Task<InboxBatch.Admission> SaveIncomingTessagesAsync(IReadOnlyList<TransportTessage.Incoming> tessages)
      {
         if(tessages[0].TessageId != _gatedTessageId || Interlocked.Increment(ref _gatedTessageDeliveryCount) != 1) return await _inner.SaveIncomingTessagesAsync(tessages);

         //The inbox uses a separate transaction to admit a tevent that it observes. The transaction commits after this method
         //returns, and the callback for its completion runs on the thread that commits it.
         if(Transaction.Current is {} inboxTransaction)
         {
            inboxTransaction.TransactionCompleted += (_, _) => _gate.AwaitPassThrough();
            return await _inner.SaveIncomingTessagesAsync(tessages);
         }

         var result = await _inner.SaveIncomingTessagesAsync(tessages);
         await _gate.AwaitPassThroughAsync();
         return result;
      }

      public Task StartAsync() => _inner.StartAsync();
      public void SaveSelfSentTessage(TransportTessage.Incoming tessage) => _inner.SaveSelfSentTessage(tessage);
      public Task SaveSelfSentTessageAsync(TransportTessage.Incoming tessage) => _inner.SaveSelfSentTessageAsync(tessage);
      public Task<bool> TryClaimForHandlingAsync(TransportTessage.Incoming tessage, CancellationToken cancellationToken) => _inner.TryClaimForHandlingAsync(tessage, cancellationToken);
      public Task<IReadOnlyList<ITessagingSqlLayer.UnhandledTessage>> GetUnhandledTessagesAsync(CancellationToken cancellationToken) => _inner.GetUnhandledTessagesAsync(cancellationToken);
      public Task DeleteHandledAsync(TransportTessage.Incoming tessage, CancellationToken cancellationToken) => _inner.DeleteHandledAsync(tessage, cancellationToken);
      public Task<bool> TryRecordFailedHandlingAttemptAsync(TransportTessage.Incoming tessage, Administration.HandlingFailure failure, TimeSpan failingDuration, CancellationToken cancellationToken) => _inner.TryRecordFailedHandlingAttemptAsync(tessage, failure, failingDuration, cancellationToken);
      public Task<DateTime> MarkAsFailedAsync(TransportTessage.Incoming tessage, CancellationToken cancellationToken) => _inner.MarkAsFailedAsync(tessage, cancellationToken);
      public Task<IReadOnlyList<ITessagingSqlLayer.FailedTessage>> GetFailedTessagesAsync(FailedTessagesQuery query, CancellationToken cancellationToken) => _inner.GetFailedTessagesAsync(query, cancellationToken);
      public Task<ITessagingSqlLayer.UnhandledTessage?> TryMarkForRetryAsync(TessageId tessageId, CancellationToken cancellationToken) => _inner.TryMarkForRetryAsync(tessageId, cancellationToken);
   }

   private protected sealed class Receiver : ExactlyOnceEndpointDeclaration<Receiver>, IEndpointIdentity
   {
      public static string Name => "RedeliveredWhileRegistering";
      public static EndpointId Id { get; } = new(Guid.Parse("52e3dd3d-eba4-45db-bc6f-6b6df9c4e74c"));

      internal ConcurrentQueue<TessageId> Handled { get; } = new();
      internal ConcurrentQueue<TessageId> Observed { get; } = new();
      internal TaskCompletionSource BothTessagesHandled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
      internal TaskCompletionSource BothTessagesObserved { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand((OrderedTommand tommand, IUnitOfWorkResolver work) => HandleAsync(tommand.Id, work));

      protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle) => handle
         .ForTevent((IOrderedTevent.Published tevent, IUnitOfWorkResolver work) => HandleAsync(tevent.Id, work));

      protected override void ObserveTevents(ITeventObservationRegistrar observe) => observe
         .ForTevent((IOrderedTevent.Published tevent, IScopeResolver _) => Record(tevent.Id, Observed, BothTessagesObserved));

      Task HandleAsync(TessageId id, IUnitOfWorkResolver work)
      {
         work.OnCommittedSuccessfully(() => Record(id, Handled, BothTessagesHandled));
         return Task.CompletedTask;
      }

      static void Record(TessageId id, ConcurrentQueue<TessageId> recorded, TaskCompletionSource bothRecorded)
      {
         recorded.Enqueue(id);
         if(recorded.Count == 2) bothRecorded.TrySetResult();
      }
   }
}
