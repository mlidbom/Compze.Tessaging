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
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._private.TessagesInFlight;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.TypeIdentifiers;
using Compze.UnitOfWork;

namespace Compze.Tessaging.InternalSpecifications;

public class When_tessages_wait_in_a_delivery_stream
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(60);

   [PCT] public async Task a_run_of_101_goes_out_as_100_and_then_1()
   {
      var exchanges = await DeliverAsync([..Enumerable.Range(0, 101).Select(_ => new OrderedTommand())]);
      exchanges.Select(it => it.Positions.Count).Must().SequenceEqual([100, 1]);
   }

   [PCT] public async Task a_run_goes_out_with_at_most_a_million_characters_of_bodies_and_a_tessage_of_more_goes_alone()
   {
      var exchanges = await DeliverAsync([CreateWithText(400_000), CreateWithText(400_000), CreateWithText(400_000), CreateWithText(1_200_000), CreateWithText(10)]);
      exchanges.Select(it => it.ToString()).Must().SequenceEqual(["1 2", "3", "4", "5"]);
   }

   [PCT] public async Task a_tessage_not_yet_queued_ends_the_run_and_the_run_after_it_is_rejected_whole_until_it_is_queued()
   {
      var exchanges = await DeliverAsync([..Enumerable.Range(0, 4).Select(_ => new OrderedTommand())], positionHeldUntilRejection: 2);
      exchanges.Select(it => it.ToString()).Must().SequenceEqual(["1", "3 4 rejected", "2 3 4"]);
   }

   static TextTommand CreateWithText(int characters) => new() { Text = new string('x', characters) };

   sealed class Exchange
   {
      readonly bool _rejected;

      internal Exchange(IReadOnlyList<int> positions, bool rejected)
      {
         Positions = positions;
         _rejected = rejected;
      }

      internal IReadOnlyList<int> Positions { get; }
      public override string ToString() => string.Join(" ", Positions) + (_rejected ? " rejected" : "");
   }

   static async Task<IReadOnlyList<Exchange>> DeliverAsync(IReadOnlyList<Remotable.ExactlyOnce.Tommand> tommands, int? positionHeldUntilRejection = null)
   {
      await using var senderHost = MatrixEndpointHost.Create();
      await using var receiverHost = MatrixEndpointHost.Create();
      var sender = senderHost.RegisterEndpoint(new Sender());
      var receiver = new Receiver(tommands.Count);
      var target = receiverHost.RegisterEndpoint(receiver);
      await senderHost.StartAsync();
      await receiverHost.StartAsync();

      var storage = sender.ServiceLocator.Resolve<Outbox.ITessageStorage>();
      foreach(var tommand in tommands) TransactionScopeBX.Execute(() => storage.SaveTessage(storage.CreateWireRepresentation(tommand, tommand.Id), [Receiver.Id]));
      var numberedTessages = (await storage.NumberCommittedTessagesAsync(maxCount: tommands.Count, CancellationToken.None)).NumberedTessages.ToDictionary(it => it.Tessage.TessageId, it => it.Tessage);
      var positions = tommands.Select((tommand, index) => (tommand.Id, Position: index + 1)).ToDictionary(it => it.Id, it => it.Position);
      var heldTommand = positionHeldUntilRejection is {} position ? tommands[position - 1] : null;

      var exchanges = new ConcurrentQueue<Exchange>();
      var rejected = NewSignal();
      var heldTommandQueued = NewSignal();
      var allRecorded = NewSignal();
      var recordedCount = 0;
      var poster = sender.ServiceLocator.Resolve<ITransportMessagePoster>();
      var recordingPoster = CallbackTransportMessagePoster.ForExactlyOnceTessages(async (batch, address, token) =>
      {
         var deliveredPositions = batch.Select(it => positions[it.Tessage.TessageId]).ToList();
         try
         {
            await poster.PostAsync(batch, address, token);
         }
         catch(PeerExchangeFailedException failure) when(failure.CallerException is DeliveryRejectedAwaitingPredecessorException)
         {
            exchanges.Enqueue(new Exchange(deliveredPositions, rejected: true));
            rejected.TrySetResult();
            if(heldTommand != null) await heldTommandQueued.Task.WaitAsync(TestTimeout, token);
            throw;
         }
         exchanges.Enqueue(new Exchange(deliveredPositions, rejected: false));
      });
      var observedStorage = new OutboxStorage(storage)
      {
         BacklogFilter = backlog => [..backlog.Where(row => row.TessageId != heldTommand?.Id)],
         MarkAsReceivedOverride = async (ids, peer) =>
         {
            await storage.MarkAsReceivedAsync(ids, peer);
            if(Interlocked.Add(ref recordedCount, ids.Count) == tommands.Count) allRecorded.SetResult();
         }
      };
      using var queues = new BestEffortTeventQueues([], [], sender.ServiceLocator.Resolve<ITypeMap>(), new NullOpTessagesInFlightTracker());
      await using(var connection = await DeliveryStreamConnection.CreateAsync(sender, target.Address!, recordingPoster, sender.ServiceLocator.Resolve<IEndpointInformationQueryTransport>(), queues, observedStorage))
      {
         connection.StartDelivery();
         if(heldTommand != null)
         {
            await rejected.Task.WaitAsync(TestTimeout);
            connection.EnqueueForExactlyOnceDelivery(numberedTessages[heldTommand.Id]);
            heldTommandQueued.SetResult();
         }
         await allRecorded.Task.WaitAsync(TestTimeout);
         await receiver.AllCommitted.Task.WaitAsync(TestTimeout);
      }

      receiver.Commits.Must().SequenceEqual(tommands.Select(it => it.Id));
      (await storage.GetUndeliveredTessagesForEndpointAsync(Receiver.Id, CancellationToken.None)).Must().BeEmpty();
      return [..exchanges];
   }

   static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

   sealed class Sender : ExactlyOnceEndpointDeclaration<Sender>, IEndpointIdentity
   {
      public static string Name => "WaitingTessagesSender";
      public static EndpointId Id { get; } = new(Guid.Parse("0b6f2a8e-4d1c-4f7a-9e35-2c8d71a4b690"));
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();
   }

   sealed class Receiver : ExactlyOnceEndpointDeclaration<Receiver>, IEndpointIdentity
   {
      readonly int _tommandCount;

      internal Receiver(int tommandCount) => _tommandCount = tommandCount;

      public static string Name => "WaitingTessagesReceiver";
      public static EndpointId Id { get; } = new(Guid.Parse("6e1d9c47-8a25-4b3f-b0d2-95f4e8a7c613"));
      internal ConcurrentQueue<TessageId> Commits { get; } = new();
      internal TaskCompletionSource AllCommitted { get; } = NewSignal();
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();
      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) =>
         handle.ForTommand((OrderedTommand tommand, IUnitOfWorkResolver work) => RecordOnCommit(tommand.Id, work))
               .ForTommand((TextTommand tommand, IUnitOfWorkResolver work) => RecordOnCommit(tommand.Id, work));

      Task RecordOnCommit(TessageId id, IUnitOfWorkResolver work)
      {
         work.OnCommittedSuccessfully(() =>
         {
            Commits.Enqueue(id);
            if(Commits.Count == _tommandCount) AllCommitted.TrySetResult();
         });
         return Task.CompletedTask;
      }
   }
}
