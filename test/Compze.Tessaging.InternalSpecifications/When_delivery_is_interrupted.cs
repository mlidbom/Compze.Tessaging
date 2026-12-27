using System.Collections.Concurrent;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.TransactionsBX;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageBus._private.BestEffortDelivery;
using Compze.Tessaging.TessageBus._private.Outbox;
using Compze.Tessaging._private.TessagesInFlight;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.TypeIdentifiers;
using Compze.UnitOfWork;

namespace Compze.Tessaging.InternalSpecifications;

public partial class When_delivery_is_interrupted
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(20);
   static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
   enum InterruptionPoint { BeforeReceipt, AfterReceipt, BeforeSenderMark, AfterSenderMark }

   //The first connection delivers the first and the second tommand in one batch, and is interrupted at the interruption point.
   //The third is saved after that connection has stopped. So the next connection's first batch contains all of the three that are
   //still undelivered.
   [PCT] public Task before_receipt_recovery_delivers_the_batch_again_together_with_what_was_saved_since() => InterruptAsync(InterruptionPoint.BeforeReceipt);
   [PCT] public Task after_receipt_a_lost_reply_delivers_the_batch_again_together_with_what_was_saved_since_without_running_any_of_it_twice() => InterruptAsync(InterruptionPoint.AfterReceipt);
   [PCT] public Task after_acknowledgement_stop_joins_the_senders_mark_of_the_batch_before_handover() => InterruptAsync(InterruptionPoint.BeforeSenderMark);
   [PCT] public Task after_the_senders_mark_recovery_starts_after_the_batch() => InterruptAsync(InterruptionPoint.AfterSenderMark);

   static async Task InterruptAsync(InterruptionPoint interruptionPoint)
   {
      await using var senderHost = MatrixEndpointHost.Create();
      await using var receiverHost = MatrixEndpointHost.Create();
      var sender = senderHost.RegisterEndpoint(new Sender());
      var receiver = new Receiver();
      var target = receiverHost.RegisterEndpoint(receiver);
      await senderHost.StartAsync();
      await receiverHost.StartAsync();
      var storage = sender.ServiceLocator.Resolve<Outbox.ITessageStorage>();
      var first = new PersistentlyFailingTommand();
      var second = new PersistentlyFailingTommand();
      var third = new PersistentlyFailingTommand();
      var names = new Dictionary<TessageId, string> { [first.Id] = "first", [second.Id] = "second", [third.Id] = "third" };
      await SaveAndNumberAsync(first, second);
      await AssertBacklogAsync((first.Id, 1), (second.Id, 2));

      var interruptionPointReached = NewSignal();
      var markCompletionTrigger = NewSignal();
      var thirdRecorded = NewSignal();
      var exchanges = new ConcurrentQueue<string>();
      var poster = sender.ServiceLocator.Resolve<ITransportMessagePoster>();
      var discovery = sender.ServiceLocator.Resolve<IEndpointInformationQueryTransport>();
      var firstPoster = CallbackTransportMessagePoster.ForExactlyOnceTessages(async (batch, address, token) =>
      {
         exchanges.Enqueue(FormatBatch(batch));
         if(interruptionPoint == InterruptionPoint.BeforeReceipt) await InterruptReplyAsync(token);
         await poster.PostAsync(batch, address, token);
         if(interruptionPoint == InterruptionPoint.AfterReceipt) await InterruptReplyAsync(token);
      });
      var firstStorage = new OutboxStorage(storage)
      {
         MarkAsReceivedOverride = async (ids, peer) =>
         {
            if(interruptionPoint == InterruptionPoint.BeforeSenderMark) await HoldMarkAsync();
            await storage.MarkAsReceivedAsync(ids, peer);
            if(interruptionPoint == InterruptionPoint.AfterSenderMark) await HoldMarkAsync();
         }
      };
      using var queues = new BestEffortTeventQueues([], [], sender.ServiceLocator.Resolve<ITypeMap>(), new NullOpTessagesInFlightTracker());
      await using(var firstConnection = await DeliveryStreamConnection.CreateAsync(sender, target.Address!, firstPoster, discovery, queues, firstStorage))
      {
         firstConnection.StartDelivery();
         try
         {
            await interruptionPointReached.Task.WaitAsync(TestTimeout);
            firstConnection.RequestDeliveryStop();
            var deliveryStopTask = firstConnection.AwaitDeliveryStoppedAsync();
            if(interruptionPoint is InterruptionPoint.BeforeSenderMark or InterruptionPoint.AfterSenderMark) deliveryStopTask.IsCompleted.Must().BeFalse();
            var undeliveredTessages = await storage.GetUndeliveredTessagesForEndpointAsync(Receiver.Id, CancellationToken.None);
            undeliveredTessages.Select(row => row.TessageId).Must().SequenceEqual(interruptionPoint == InterruptionPoint.AfterSenderMark ? [] : [first.Id, second.Id]);
            markCompletionTrigger.TrySetResult();
            await deliveryStopTask.WaitAsync(TestTimeout);
         }
         finally { markCompletionTrigger.TrySetResult(); }
      }
      exchanges.Must().SequenceEqual(["first second"]);
      await SaveAndNumberAsync(third);
      if(interruptionPoint is InterruptionPoint.BeforeReceipt or InterruptionPoint.AfterReceipt) await AssertBacklogAsync((first.Id, 1), (second.Id, 2), (third.Id, 3));
      else await AssertBacklogAsync((third.Id, 3));

      var replayPoster = CallbackTransportMessagePoster.ForExactlyOnceTessages(async (batch, address, token) =>
      {
         exchanges.Enqueue(FormatBatch(batch));
         await poster.PostAsync(batch, address, token);
      });
      var recoveredStorage = new OutboxStorage(storage)
      {
         MarkAsReceivedOverride = async (ids, peer) =>
         {
            await storage.MarkAsReceivedAsync(ids, peer);
            if(ids.Contains(third.Id)) thirdRecorded.SetResult();
         }
      };
      await using var nextConnection = await DeliveryStreamConnection.CreateAsync(sender, target.Address!, replayPoster, discovery, queues, recoveredStorage);
      nextConnection.StartDelivery();
      await thirdRecorded.Task.WaitAsync(TestTimeout);
      await receiver.ThreeTommandsCommitted.Task.WaitAsync(TestTimeout);
      receiver.Commits.Must().SequenceEqual([first.Id, second.Id, third.Id]);
      exchanges.Must().SequenceEqual(interruptionPoint is InterruptionPoint.BeforeReceipt or InterruptionPoint.AfterReceipt ? ["first second", "first second third"] : ["first second", "third"]);
      (await storage.GetUndeliveredTessagesForEndpointAsync(Receiver.Id, CancellationToken.None)).Must().BeEmpty();

      //The tommands are numbered before a stream starts, so that the stream loads them as its backlog and sends all of them in
      //its first exchange.
      async Task SaveAndNumberAsync(params PersistentlyFailingTommand[] tommands)
      {
         foreach(var tommand in tommands) TransactionScopeBX.Execute(() => storage.SaveTessage(storage.CreateWireRepresentation(tommand, tommand.Id), [Receiver.Id]));
         await storage.NumberCommittedTessagesAsync(maxCount: tommands.Length, CancellationToken.None);
      }

      //The start of the first stream schedules a numbering round, which may number the third tommand even after that stream has
      //stopped. Recovery loads the committed backlog, whichever round assigned the numbers.
      async Task AssertBacklogAsync(params (TessageId Id, long? SequenceNumber)[] expected)
      {
         var backlog = await storage.GetUndeliveredTessagesForEndpointAsync(Receiver.Id, CancellationToken.None);
         backlog.Select(it => (it.TessageId, it.DeliveryStreamSequenceNumber)).Must().SequenceEqual(expected);
      }

      string FormatBatch(IReadOnlyList<(TransportTessage.Outgoing Tessage, long PredecessorSequenceNumber)> batch) =>
         string.Join(" ", batch.Select(it => names[it.Tessage.TessageId]));
      async Task InterruptReplyAsync(CancellationToken token)
      {
         interruptionPointReached.SetResult();
         await Task.Delay(Timeout.InfiniteTimeSpan, token);
      }
      async Task HoldMarkAsync()
      {
         interruptionPointReached.SetResult();
         await markCompletionTrigger.Task.WaitAsync(TestTimeout);
      }
   }

   sealed class Sender : ExactlyOnceEndpointDeclaration<Sender>, IEndpointIdentity
   {
      public static string Name => "InterruptedSender";
      public static EndpointId Id { get; } = new(Guid.Parse("592b746f-3554-4356-8442-f1e98aa5bba0"));
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();
   }

   sealed class Receiver : ExactlyOnceEndpointDeclaration<Receiver>, IEndpointIdentity
   {
      public static string Name => "InterruptedReceiver";
      public static EndpointId Id { get; } = new(Guid.Parse("d1893248-84cf-4444-856f-e709bcc0741c"));
      internal ConcurrentQueue<TessageId> Commits { get; } = new();
      internal ConcurrentQueue<int> Tevents { get; } = new();
      internal TaskCompletionSource ThreeTommandsCommitted { get; } = NewSignal();
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();
      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) =>
         handle.ForTommand((PersistentlyFailingTommand tommand, IUnitOfWorkResolver work) =>
         {
            work.OnCommittedSuccessfully(() =>
            {
               Commits.Enqueue(tommand.Id);
               if(Commits.Count == 3) ThreeTommandsCommitted.TrySetResult();
            });
            return Task.CompletedTask;
         });
      protected override void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle) =>
         handle.ForTevent((INumberTevent.Published tevent) => Tevents.Enqueue(tevent.SequenceNumber));
   }
}
