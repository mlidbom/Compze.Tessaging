using System.Collections.Concurrent;
using Compze.DependencyInjection;
using Compze.Must;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageBus._private;
using Compze.Tessaging.TessageBus._private.BestEffortDelivery;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._internal.TessagesInFlight;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.TessagesInFlight;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging.InternalSpecifications;

public partial class When_delivery_is_interrupted
{
   [PCT] public Task a_failed_probe_logs_a_warning_and_preserves_the_queued_tevents_in_order_until_a_successful_probe() => InterruptBestEffortDeliveryAsync(queueForPeer: true);
   [PCT] public Task a_peer_not_queued_for_drops_the_queued_stream_and_sends_the_next_publish_without_a_probe() => InterruptBestEffortDeliveryAsync(queueForPeer: false);

   [PCT] public async Task retiring_a_stuck_sender_reports_a_fatal_failure_and_retains_ownership_until_its_send_ends()
   {
      await using var senderHost = MatrixEndpointHost.Create();
      await using var receiverHost = MatrixEndpointHost.Create();
      var sender = senderHost.RegisterEndpoint(new Sender());
      var target = receiverHost.RegisterEndpoint(new Receiver());
      await senderHost.StartAsync();
      await receiverHost.StartAsync();
      var map = sender.ServiceLocator.Resolve<ITypeMap>();
      var serializer = sender.ServiceLocator.Resolve<TessagingSerializer>();
      using var queues = new BestEffortTeventQueues([], [], map, new NullOpTessagesInFlightTracker());
      var sendStarted = NewSignal();
      var sendCompletionTrigger = NewSignal();
      var poster = CallbackTransportMessagePoster.ForBestEffortTevents((_, _, _) => { sendStarted.SetResult(); return sendCompletionTrigger.Task; });
      await using var connection = await DeliveryStreamConnection.CreateAsync(sender, target.Address!, poster, sender.ServiceLocator.Resolve<IEndpointInformationQueryTransport>(), queues);
      connection.StartDelivery();
      var queue = queues.GetOrCreateQueue(Receiver.Id);
      queue.TryReserveSlot().Must().BeTrue();
      var position = queue.EnqueueReservedTevent(TransportTessage.Outgoing.Create(PublisherTevent.WrapTevent(new SequencedBestEffortTevent()), TessageId.New(), map, serializer));
      position.Must().NotBeNull();
      queue.Commit(position!).Must().BeTrue();
      //The router's fatal-failure reporter is independent of the test hosts that provide the real transport.
      var fatalFailures = new FatalFailures();
      Task? retireTask = null;
      try
      {
         await sendStarted.Task.WaitAsync(TestTimeout);
         connection.RequestDeliveryStop();
         retireTask = connection.RetireAsync(fatalFailures);
         await fatalFailures.FirstReported.WaitAsync(TestTimeout);
         (fatalFailures.Reported.Single() is TimeoutException).Must().BeTrue();
         fatalFailures.Reported.Single().Message.Must().Contain(Receiver.Id.ToString());
         retireTask.IsCompleted.Must().BeFalse();
      }
      finally
      {
         sendCompletionTrigger.TrySetResult();
         if(retireTask != null) await retireTask.WaitAsync(TestTimeout);
      }
   }

   static async Task InterruptBestEffortDeliveryAsync(bool queueForPeer)
   {
      await using var senderHost = MatrixEndpointHost.Create();
      await using var receiverHost = MatrixEndpointHost.Create();
      var sender = senderHost.RegisterEndpoint(new Sender());
      var receiver = new Receiver();
      var target = receiverHost.RegisterEndpoint(receiver);
      await senderHost.StartAsync();
      await receiverHost.StartAsync();

      var serializer = sender.ServiceLocator.Resolve<TessagingSerializer>();
      var map = sender.ServiceLocator.Resolve<ITypeMap>();
      var tracker = target.ServiceLocator.Resolve<ITessagesInFlightTracker>();
      using var queues = new BestEffortTeventQueues([], queueForPeer ? [] : [Receiver.Id], map, tracker);
      var queue = queues.GetOrCreateQueue(Receiver.Id);
      var firstPostStarted = NewSignal();
      var firstFailureTrigger = NewSignal();
      var posted = new ConcurrentQueue<int>();
      var numbers = new ConcurrentDictionary<TessageId, int>();
      var transport = sender.ServiceLocator.Resolve<ITransportMessagePoster>();
      var poster = CallbackTransportMessagePoster.ForBestEffortTevents(async (outgoing, address, token) =>
      {
         var number = numbers[outgoing.TessageId];
         posted.Enqueue(number);
         if(number == 1)
         {
            firstPostStarted.SetResult();
            await firstFailureTrigger.Task.WaitAsync(TestTimeout, token);
            throw PeerExchangeFailedException.FromMissingReply(address, new IOException("The in-flight tevent lost its reply."));
         }
         await transport.PostAsync(outgoing, address, token);
      });
      var discoveryTransport = new OutageSimulatingQueryTransport(sender.ServiceLocator.Resolve<IEndpointInformationQueryTransport>());
      await using var connection = await DeliveryStreamConnection.CreateAsync(sender, target.Address!, poster, discoveryTransport, queues, tracker: tracker);
      connection.StartDelivery();
      try
      {
         Publish(1);
         await firstPostStarted.Task.WaitAsync(TestTimeout);
         Publish(2);
         Publish(3);
         firstFailureTrigger.TrySetResult();
         if(queueForPeer)
         {
            await discoveryTransport.RecoveryWaitStarted.Task.WaitAsync(TestTimeout);
            posted.Must().SequenceEqual([1]);
            receiver.Tevents.Must().BeEmpty();
         }
         else await tracker.AwaitNoTessagesInFlightAsync(new WaitTimeout(TestTimeout));

         Publish(4);
         discoveryTransport.RecoveryTrigger.TrySetResult();
         await tracker.AwaitNoTessagesInFlightAsync(new WaitTimeout(TestTimeout));
         receiver.Tevents.Must().SequenceEqual(queueForPeer ? [2, 3, 4] : [4]);
         posted.Must().SequenceEqual(queueForPeer ? [1, 2, 3, 4] : [1, 4]);
         discoveryTransport.ProbeCount.Must().Be(queueForPeer ? 2 : 0);
         if(queueForPeer)
         {
            var output = Xunit.TestContext.Current.TestOutputHelper!.Output;
            output.Split('\n').Must().Satisfy(lines => lines.Any(it => it.Contains(" WRN ", StringComparison.Ordinal)
                                                                   && it.Contains("Probing endpoint", StringComparison.Ordinal)
                                                                   && it.Contains(Receiver.Id.ToString(), StringComparison.Ordinal)));
         }
      }
      finally
      {
         firstFailureTrigger.TrySetResult();
         discoveryTransport.RecoveryTrigger.TrySetResult();
      }

      void Publish(int number)
      {
         var tevent = PublisherTevent.WrapTevent(new SequencedBestEffortTevent { SequenceNumber = number });
         var outgoing = TransportTessage.Outgoing.Create(tevent, TessageId.New(), map, serializer);
         numbers[outgoing.TessageId] = number;
         queue.TryReserveSlot().Must().BeTrue();
         tracker.BestEffortDeliveryQueued(outgoing, Receiver.Id);
         var position = queue.EnqueueReservedTevent(outgoing);
         position.Must().NotBeNull();
         queue.Commit(position!).Must().BeTrue();
      }
   }

   sealed class OutageSimulatingQueryTransport : IEndpointInformationQueryTransport
   {
      readonly IEndpointInformationQueryTransport _inner;
      int _queryCount;

      internal OutageSimulatingQueryTransport(IEndpointInformationQueryTransport inner) => _inner = inner;

      internal int ProbeCount => Volatile.Read(ref _queryCount) - 1; //The first query establishes the connection.
      internal TaskCompletionSource RecoveryWaitStarted { get; } = NewSignal();
      internal TaskCompletionSource RecoveryTrigger { get; } = NewSignal();
      public async Task<TResult> GetAsync<TResult>(ITuery<TResult> query, EndpointAddress address, CancellationToken cancellationToken = default) where TResult : class
      {
         var queryNumber = Interlocked.Increment(ref _queryCount);
         if(queryNumber == 2) throw PeerExchangeFailedException.FromSendPreparationFailure("The first discovery probe failed.");
         if(queryNumber == 3)
         {
            RecoveryWaitStarted.SetResult();
            await RecoveryTrigger.Task.WaitAsync(TestTimeout, cancellationToken);
         }
         return await _inner.GetAsync(query, address, cancellationToken);
      }

      public TResult Get<TResult>(ITuery<TResult> query, EndpointAddress address, CancellationToken cancellationToken = default) where TResult : class =>
         throw new NotSupportedException("An endpoint's discovery gets asynchronously: only a pure client's synchronous Connect gets synchronously.");
   }
}
