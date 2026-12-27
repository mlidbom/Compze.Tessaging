using Compze.Internals.Contracts;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Logging;
using Compze.Internals.TransactionsBX;
using Compze.Threading.Tasks;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging._private.Transport;
using System.Transactions;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;
using Compze.Tessaging.TessageBus._internal;
using Compze.Tessaging.Peers._private;

namespace Compze.Tessaging.TessageBus._private.Outbox;

// ReSharper disable once ClassCannotBeInstantiated False positive: Outbox..cs creates the instance.
partial class Outbox
{
   partial class TessageStorage : ITessageStorage
   {
      // ReSharper disable once MemberHidesStaticFromOuterClass
      internal static void RegisterWith(IComponentRegistrar registrar)
         => registrar.Register(Singleton.For<ITessageStorage>()
                                        .CreatedBy((ITessagingSqlLayer.IOutboxSqlLayer sqlLayer, ITypeMap typeMap, TessagingSerializer serializer,
                                                    KnownPeerMap knownPeers, IComponentSet<ITessagingSqlLayer.IDomainDatabaseFailures> databaseFailures, TimeProvider clock)
                                                      => new TessageStorage(sqlLayer, typeMap, serializer, knownPeers, databaseFailures, clock)));

      readonly ITessagingSqlLayer.IOutboxSqlLayer _sqlLayer;
      readonly TimeProvider _clock;
      readonly ITypeMap _typeMap;
      readonly TessagingSerializer _serializer;
      readonly IReadOnlyList<ITessagingSqlLayer.IDomainDatabaseFailures> _databaseFailures;

      TessageStorage(ITessagingSqlLayer.IOutboxSqlLayer sqlLayer, ITypeMap typeMap, TessagingSerializer serializer, KnownPeerMap knownPeers,
                     IEnumerable<ITessagingSqlLayer.IDomainDatabaseFailures> databaseFailures, TimeProvider clock)
      {
         _databaseFailures = [..databaseFailures];
         _knownPeers = knownPeers;
         _sqlLayer = sqlLayer;
         _typeMap = typeMap;
         _clock = clock;
         _serializer = serializer;
      }

      public TransportTessage.Outgoing CreateWireRepresentation(ITessage tessage, TessageId deduplicationId) =>
         TransportTessage.Outgoing.Create(tessage, deduplicationId, _typeMap, _serializer);

      public void SaveTessage(TransportTessage.Outgoing tessage, IReadOnlyList<EndpointId> receiverEndpointIds, ITessagingSqlLayer.HeldDeliveries? heldDeliveries = null)
      {
         if(heldDeliveries != null) PrepareHeldDeliveries(heldDeliveries);
         using var save = new TransactionScope();
         _sqlLayer.SaveTessage(new ITessagingSqlLayer.OutboxTessageWithReceivers(tessage.Body, tessage.Type, tessage.TessageId, receiverEndpointIds, heldDeliveries));
         save.Complete();
      }

      public async Task SaveTessageAsync(TransportTessage.Outgoing tessage, IReadOnlyList<EndpointId> receiverEndpointIds, ITessagingSqlLayer.HeldDeliveries? heldDeliveries = null)
      {
         if(heldDeliveries != null) PrepareHeldDeliveries(heldDeliveries);
         await TransactionScopeBX.ExecuteAsync(async () => await _sqlLayer.SaveTessageAsync(new ITessagingSqlLayer.OutboxTessageWithReceivers(tessage.Body, tessage.Type, tessage.TessageId, receiverEndpointIds, heldDeliveries), CancellationToken.None).caf()).caf();
      }

      public async Task<long> GetDeliveryStreamPredecessorSequenceNumberAsync(EndpointId receiverId, long sequenceNumber, CancellationToken cancellationToken) =>
         await _sqlLayer.GetDeliveryStreamPredecessorSequenceNumberAsync(receiverId, sequenceNumber, cancellationToken).caf();

      public async Task MarkAsReceivedAsync(IReadOnlyList<TessageId> tessageIds, EndpointId receiverId)
      {
         Argument.Assert(tessageIds.Count > 0);
         var marked = await RetryDeadlockVictimAsync("marking a batch received", () => _sqlLayer.MarkAsReceivedAsync(tessageIds, receiverId), CancellationToken.None).caf();
         if(marked != tessageIds.Count)
            this.Log().Info($"{tessageIds.Count - marked} of the {tessageIds.Count} tessages to endpoint {receiverId.Value} were already marked as received. Batch: {string.Join(", ", tessageIds)}");
      }

      public Task<int> DeleteReceivedTessagesExceptRequiredPredecessorsAsync(EndpointId receiverId, int maxCount, CancellationToken cancellationToken) =>
         RetryDeadlockVictimAsync("deleting received outbox tessages", () => TransactionScopeBX.ExecuteAsync(async () =>
         {
            var deletableTessageIds = await _sqlLayer.GetDeletableReceivedTessageIdsAsync(receiverId, maxCount, cancellationToken).caf();
            await _sqlLayer.DeleteReceivedTessagesAsync(receiverId, deletableTessageIds, cancellationToken).caf();
            return deletableTessageIds.Count;
         }), cancellationToken);

      public async Task<bool> TryMarkStrandedTessageAsReceivedAsync(EndpointId receiverId, long sequenceNumber, CancellationToken cancellationToken)
      {
         if(!await _sqlLayer.TryMarkStrandedTessageAsReceivedAsync(receiverId, sequenceNumber, cancellationToken).caf()) return false;
         this.Log().Warning($"Endpoint {receiverId.Value} reports that it has admitted the tessage with sequence number {sequenceNumber} in the delivery stream to it. This endpoint had marked the tessage as stranded before it recorded the delivery. The tessage is now recorded as received, and delivery continues.");
         return true;
      }

      public async Task RecordDeliveryFailureAsync(TessageId tessageId, EndpointId receiverId, Exception? exception, CancellationToken cancellationToken)
      {
         var failureReason = exception != null
                                ? $"{exception.GetType().Name}: {exception.Message}\n{exception.StackTrace}"
                                : "Unknown failure";

         await _sqlLayer.RecordDeliveryFailureAsync(tessageId, receiverId, failureReason, _clock.GetUtcNow().UtcDateTime, cancellationToken).caf();
      }

      public async Task<IReadOnlyList<ITessagingSqlLayer.UndeliveredTessage>> GetUndeliveredTessagesForEndpointAsync(EndpointId endpointId, CancellationToken cancellationToken) =>
         await _sqlLayer.GetUndeliveredTessagesForEndpointAsync(endpointId, cancellationToken).caf();

      const int MaxStrandedTessagesPerStatement = 500;

      public Task MarkUndeliveredTessagesAsStrandedAsync(EndpointId endpointId, IReadOnlyList<TessageId> tessageIds, CancellationToken cancellationToken) =>
         RetryDeadlockVictimAsync("stranding the tessages that a peer no longer handles", () => TransactionScopeBX.ExecuteAsync(async () =>
         {
            foreach(var chunk in tessageIds.Chunk(MaxStrandedTessagesPerStatement))
               await _sqlLayer.MarkUndeliveredTessagesAsStrandedAsync(endpointId, chunk, cancellationToken).caf();
            cancellationToken.ThrowIfCancellationRequested();
            return tessageIds.Count;
         }), cancellationToken);

      static readonly EndpointId NumberingLockId = new(new Guid("5e9a7c1e-0b4f-4d55-9a37-1c0f6a2b8d01"));

      public async Task<NumberingRoundResult> NumberCommittedTessagesAsync(int maxCount, CancellationToken cancellationToken)
      {
         var (result, resolutions) = await RetryDeadlockVictimAsync("numbering the committed outbox rows", () => RunNumberingRoundAsync(maxCount, cancellationToken), cancellationToken).caf();
         HeldTeventResolution.Log(resolutions);
         return result;
      }

      Task<(NumberingRoundResult Result, IReadOnlyCollection<HeldTeventResolution> Resolutions)> RunNumberingRoundAsync(int maxCount, CancellationToken cancellationToken) =>
         TransactionScopeBX.ExecuteAsync(async () =>
         {
            await _sqlLayer.LockDeliveryStreamCounterAsync(NumberingLockId, cancellationToken).caf();
            var bound = await _sqlLayer.GetUnnumberedUpperBoundAsync(cancellationToken).caf();
            if(bound == 0) return (NumberingRoundResult.Empty, (IReadOnlyCollection<HeldTeventResolution>)[]);
            var (unnumbered, hasMore) = await ReadCompleteTessageRowsAsync(bound, maxCount, cancellationToken).caf();
            var numbered = new List<(EndpointId ReceiverId, TransportTessage.Outgoing Tessage)>();
            var unresolvedHeldTevents = new HashSet<(EndpointId ReceiverId, TessageId TessageId)>();
            var resolutions = new List<HeldTeventResolution>();
            //The receivers' counters are locked in the order of the receivers' ids. Every numbering round uses the same order.
            foreach(var receiverTessages in unnumbered.GroupBy(it => it.ReceiverId).OrderBy(it => it.Key.Value))
            {
               IReadOnlyList<ITessagingSqlLayer.UnnumberedTessage> rows = [..receiverTessages];
               if(await FindHeldTeventsInRowsAsync(receiverTessages.Key, rows, cancellationToken).caf() is { Count: > 0 } held)
               {
                  //The peer is looked up while this round holds the lock on the numbering. ResolveHeldTeventsAsync relies on
                  //that. If the peer hasn't advertised yet, the tevents held for it are numbered with the others, and resolved
                  //once it has.
                  if(_knownPeers.FindAdvertisedPeer(receiverTessages.Key) is {} advertisedPeer)
                  {
                     var resolution = await ResolveAsync(advertisedPeer, held, cancellationToken).caf();
                     resolutions.Add(resolution);
                     rows = resolution.GetRowsToDeliver(rows);
                     if(rows.Count == 0) continue;
                  } else
                  {
                     unresolvedHeldTevents.UnionWith(held.Select(it => (receiverTessages.Key, it.TessageId)));
                  }
               }

               var lastAssigned = await _sqlLayer.LockDeliveryStreamCounterAsync(receiverTessages.Key, cancellationToken).caf();
               var numberedReceiverTessages = rows.Select((it, index) => new TransportTessage.Outgoing(it.TypeId, it.SerializedTessage, it.TessageId, lastAssigned + 1 + index)).ToList();
               await _sqlLayer.NumberAsync(receiverTessages.Key, [..numberedReceiverTessages.Select(it => (it.TessageId, it.DeliveryStreamSequenceNumber._assert().NotNull().Value))], lastAssigned + numberedReceiverTessages.Count, cancellationToken).caf();
               numbered.AddRange(numberedReceiverTessages.Select(it => (receiverTessages.Key, it)));
            }
            return (new NumberingRoundResult(numbered, unresolvedHeldTevents, hasMore), resolutions);
         });

      async Task<(IReadOnlyList<ITessagingSqlLayer.UnnumberedTessage> Rows, bool HasMore)> ReadCompleteTessageRowsAsync(long bound, int maxCount, CancellationToken cancellationToken)
      {
         for(var limit = maxCount;; limit *= 2)
         {
            var rows = await _sqlLayer.GetUnnumberedTessagesUpToAsync(bound, limit + 1, cancellationToken).caf();
            if(rows.Count <= limit) return (rows, HasMore: false);

            var firstTessageIdBeyondLimit = rows[limit].TessageId;
            var completeTessageRows = rows.TakeWhile(it => it.TessageId != firstTessageIdBeyondLimit).ToList();
            if(completeTessageRows.Count > 0) return (completeTessageRows, HasMore: true);
         }
      }

      async Task<TResult> RetryDeadlockVictimAsync<TResult>(string operation, Func<Task<TResult>> attempt, CancellationToken stopping)
      {
         const int MaxAttempts = 5;
         for(var number = 1; ; number++)
         {
            try
            {
               return await attempt().caf();
            }
            catch(Exception failure) when(number < MaxAttempts && !stopping.IsCancellationRequested && Transaction.Current == null
                                          && FindDeadlockReportingDatabase(failure) is {} database)
            {
               this.Log().Warning(failure, $"{database.Engine} rolled back the transaction {operation} as a deadlock victim. Retrying, attempt {number + 1} of {MaxAttempts}.");
            }
            catch(Exception failure) when(stopping.IsCancellationRequested && FindDeadlockReportingDatabase(failure) is {} database)
            {
               throw new OperationCanceledException($"{database.Engine} rolled back the transaction {operation} as a deadlock victim. The transaction is not retried, because it has been cancelled.", failure, stopping);
            }
         }

         ITessagingSqlLayer.IDomainDatabaseFailures? FindDeadlockReportingDatabase(Exception failure) => _databaseFailures.FirstOrDefault(it => it.IsDeadlockVictim(failure));
      }

      public async Task<IReadOnlyList<(EndpointId PeerId, long Count)>> StartAsync()
      {
         await _sqlLayer.InitAsync().caf();
         var heldCounts = await _sqlLayer.CountHeldTeventsAsync(CancellationToken.None).caf();
         if(heldCounts.Count > 0) _mayHaveHeldTevents = true;
         return heldCounts;
      }
   }
}
