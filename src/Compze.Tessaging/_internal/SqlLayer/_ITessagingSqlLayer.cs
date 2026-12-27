using Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;
using Compze.Tessaging.Endpoints;
using Compze.TypeIdentifiers;

using Compze.Tessaging._private.Transport;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.TessageBus._private;
using Compze.Internals.Contracts;
using Compze.Threading;

namespace Compze.Tessaging._internal.SqlLayer;

interface ITessagingSqlLayer
{
   public interface IDomainDatabaseFailures
   {
      string Engine { get; }

      bool IsDeadlockVictim(Exception failure);
   }

   public interface IOutboxSqlLayer
   {
      Task SaveTessageAsync(OutboxTessageWithReceivers tessageWithReceivers, CancellationToken cancellationToken);

      void SaveTessage(OutboxTessageWithReceivers tessageWithReceivers);

      Task<long> GetDeliveryStreamPredecessorSequenceNumberAsync(EndpointId receiverId, long sequenceNumber, CancellationToken cancellationToken);

      Task<int> MarkAsReceivedAsync(IReadOnlyList<TessageId> tessageIds, EndpointId endpointId);

      Task<IReadOnlyList<TessageId>> GetDeletableReceivedTessageIdsAsync(EndpointId receiverId, int maxCount, CancellationToken cancellationToken);

      Task DeleteReceivedTessagesAsync(EndpointId receiverId, IReadOnlyList<TessageId> tessageIds, CancellationToken cancellationToken);

      Task<bool> TryMarkStrandedTessageAsReceivedAsync(EndpointId receiverId, long sequenceNumber, CancellationToken cancellationToken);

      Task RecordDeliveryFailureAsync(TessageId tessageId, EndpointId endpointId, string failureReason, DateTime lastAttemptUtc, CancellationToken cancellationToken);

      Task<IReadOnlyList<UndeliveredTessage>> GetUndeliveredTessagesForEndpointAsync(EndpointId endpointId, CancellationToken cancellationToken);

      Task<UndeliveredTessagesOfRemovedTypes> GetUndeliveredTessagesOfRemovedTypesAsync(CancellationToken cancellationToken);

      void StoreTypeClosure(TeventTypeClosure typeClosure);

      Task<IReadOnlyList<string>> GetTypeClosureTypeIdsAsync(Guid typeClosureId, CancellationToken cancellationToken);

      Task<IReadOnlyList<(EndpointId PeerId, long Count)>> CountHeldTeventsAsync(CancellationToken cancellationToken);

      Task<IReadOnlyList<HeldTevent>> GetHeldTeventsAsync(EndpointId peerId, int maxCount, CancellationToken cancellationToken);

      Task<IReadOnlyList<HeldTevent>> FindHeldTeventsByIdsAsync(EndpointId peerId, IReadOnlyList<TessageId> tessageIds, CancellationToken cancellationToken);

      Task DeleteHeldTeventMarksAsync(EndpointId peerId, IReadOnlyList<TessageId> tessageIds, CancellationToken cancellationToken);

      Task DeleteUndeliveredTessagesAsync(EndpointId receiverId, IReadOnlyList<TessageId> tessageIds, CancellationToken cancellationToken);

      Task MarkUndeliveredTessagesAsStrandedAsync(EndpointId endpointId, IReadOnlyList<TessageId> tessageIds, CancellationToken cancellationToken);

      Task<long> LockDeliveryStreamCounterAsync(EndpointId receiverId, CancellationToken cancellationToken);

      Task<long> GetUnnumberedUpperBoundAsync(CancellationToken cancellationToken);

      Task<IReadOnlyList<UnnumberedTessage>> GetUnnumberedTessagesUpToAsync(long bound, int maxCount, CancellationToken cancellationToken);

      Task NumberAsync(EndpointId receiverId, IReadOnlyList<(TessageId TessageId, long SequenceNumber)> numbers, long lastAssigned, CancellationToken cancellationToken);

      Task InitAsync();
   }

   public interface IInboxSqlLayer : ITommandExecutionSqlLayer
   {
      Task<InboxBatch.Admission> AdmitAsync(InboxBatch batch);

      Task OpenSelfSendStreamAsync(EndpointId endpointId);

      void SaveSelfSentTessage(TessageId tessageId, TypeId typeId, string serializedTessage, EndpointId endpointId);

      Task SaveSelfSentTessageAsync(TessageId tessageId, TypeId typeId, string serializedTessage, EndpointId endpointId, CancellationToken cancellationToken);

      ///<summary>Waits while another transaction has claimed the tessage. The claim lasts until the ambient transaction ends.</summary>
      Task<bool> TryClaimForHandlingAsync(TessageId tessageId, CancellationToken cancellationToken);

      Task<IReadOnlyList<UnhandledTessage>> GetUnhandledTessagesAsync(CancellationToken cancellationToken);

      Task<int> DeleteHandledAsync(TessageId tessageId, CancellationToken cancellationToken);

      Task<int> RecordFailedHandlingAttemptAsync(TessageId tessageId, string exceptionStackTrace, string exceptionMessage, string exceptionType, TimeSpan failingDuration, CancellationToken cancellationToken);

      Task<int> MarkAsFailedAsync(TessageId tessageId, TypeId storedType, TypeId? wrappedTeventType, DateTime markedFailedUtc, CancellationToken cancellationToken);

      Task<IReadOnlyList<FailedTessage>> GetFailedTessagesAsync(FailedTessagesQuery query, CancellationToken cancellationToken);

      Task<UnhandledTessage?> TryMarkForRetryAsync(TessageId tessageId, CancellationToken cancellationToken);

      Task InitAsync(bool includeUnhandledTessageTypes = true);
   }

   public interface IPeerRegistrySqlLayer
   {
      Task SaveAdvertisementAsync(EndpointId peerId, IReadOnlySet<string> handledTessageTypes, CancellationToken cancellationToken);

      Task<IReadOnlyList<PersistedPeer>> GetPeersAsync(CancellationToken cancellationToken);

      Task InitAsync();
   }

   public class PersistedPeer(EndpointId id, IReadOnlySet<string> handledTessageTypes)
   {
      public EndpointId Id { get; } = id;

      //todo: We seem to always serialize and persist TypeIds as nothing more than strings. We should have a value type for this.
      public IReadOnlySet<string> HandledTessageTypes { get; } = handledTessageTypes;
   }

   public class OutboxTessageWithReceivers(string serializedTessage, TypeId typeId, TessageId tessageId, IEnumerable<EndpointId> receiverEndpointIds, HeldDeliveries? heldDeliveries = null)
   {
      internal string SerializedTessage { get; } = serializedTessage;
      internal TypeId TypeId { get; } = typeId;
      internal TessageId TessageId { get; } = tessageId;

      ///<summary>Includes the peers of <see cref="HeldDeliveries"/>.</summary>
      internal IReadOnlyList<EndpointId> ReceiverEndpointIds { get; } = [.. receiverEndpointIds, ..heldDeliveries?.PeerIds ?? []];

      internal HeldDeliveries? HeldDeliveries { get; } = heldDeliveries;
   }

   public class HeldDeliveries
   {
      internal HeldDeliveries(IReadOnlyList<EndpointId> peerIds, TeventTypeClosure typeClosure)
      {
         Argument.Assert(peerIds.Count > 0);
         PeerIds = peerIds;
         TypeClosure = typeClosure;
      }

      internal IReadOnlyList<EndpointId> PeerIds { get; }

      internal TeventTypeClosure TypeClosure { get; }
   }

   public class HeldTevent(TessageId tessageId, TypeId typeId, Guid typeClosureId)
   {
      internal TessageId TessageId { get; } = tessageId;
      internal TypeId TypeId { get; } = typeId;
      internal Guid TypeClosureId { get; } = typeClosureId;
   }

   public class UndeliveredTessage(TessageId tessageId, long? deliveryStreamSequenceNumber, TypeId typeId, string serializedTessage)
   {
      internal TessageId TessageId { get; } = tessageId;
      internal long? DeliveryStreamSequenceNumber { get; } = deliveryStreamSequenceNumber;
      internal TypeId TypeId { get; } = typeId;
      internal string SerializedTessage { get; } = serializedTessage;
   }

   public class UnnumberedTessage(EndpointId receiverId, TessageId tessageId, TypeId typeId, string serializedTessage)
   {
      internal EndpointId ReceiverId { get; } = receiverId;
      internal TessageId TessageId { get; } = tessageId;
      internal TypeId TypeId { get; } = typeId;
      internal string SerializedTessage { get; } = serializedTessage;
   }

   public class UnhandledTessage(TessageId tessageId, EndpointId senderEndpointId, InboxTessageTypes.TessageType type, string serializedTessage, int failedHandlingAttempts, TimeSpan failingDuration)
   {
      internal TessageId TessageId { get; } = tessageId;

      internal EndpointId SenderEndpointId { get; } = senderEndpointId;

      internal InboxTessageTypes.TessageType Type { get; } = type;
      internal string SerializedTessage { get; } = serializedTessage;

      internal int FailedHandlingAttempts { get; } = failedHandlingAttempts;

      internal TimeSpan FailingDuration { get; } = failingDuration;
   }

   public class FailedTessage(long generatedId, TessageId tessageId, EndpointId senderEndpointId, InboxTessageTypes types, int storedTypeId, int? wrappedTypeId, string serializedTessage, int failedHandlingAttempts, TimeSpan failingDuration, DateTime markedFailedUtc, string exceptionType, string exceptionMessage, string exceptionStackTrace)
   {
      internal long GeneratedId { get; } = generatedId;

      internal TessageId TessageId { get; } = tessageId;

      internal EndpointId SenderEndpointId { get; } = senderEndpointId;

      readonly InboxTessageTypes _types = types;
      readonly int _storedTypeId = storedTypeId;
      readonly int? _wrappedTypeId = wrappedTypeId;

      internal InboxTessageTypes.TessageType Type => _types.GetTessageType(_storedTypeId, _wrappedTypeId);

      internal bool CanBeRetried => !Type.IsRemoved && !Type.IsNonTransactionalTommand;

      internal ITessage DeserializeApplicationTessage(ITypeMap typeMap, TessagingSerializer serializer)
      {
         var incoming = new TransportTessage.Incoming(SerializedTessage, Type.StoredType.CanonicalString, TessageId, typeMap, serializer);
         incoming.GetOrDeserializeTessage();
         return incoming.DeserializedApplicationTessage._assert().NotNull();
      }

      internal string SerializedTessage { get; } = serializedTessage;

      internal int FailedHandlingAttempts { get; } = failedHandlingAttempts;

      internal TimeSpan FailingDuration { get; } = failingDuration;

      internal DateTime MarkedFailedUtc { get; } = markedFailedUtc;

      internal string ExceptionType { get; } = exceptionType;

      internal string ExceptionMessage { get; } = exceptionMessage;
      internal string ExceptionStackTrace { get; } = exceptionStackTrace;
   }

   public interface IEndpointCatalogSqlLayer
   {
      Task<IReadOnlyList<EndpointCatalogEntry>> GetEntriesAsync();

      Task<EndpointCatalogEntry?> GetEntryByNameAsync(string endpointName);
      Task<EndpointCatalogEntry?> GetEntryByEndpointIdAsync(EndpointId endpointId);

      Task<bool> TryInsertEntryAsync(string endpointName, EndpointId endpointId, DateTime utcNow);

      Task<IAsyncDisposable?> TryTakeProcessLockAsync(string lockName, string purpose, Action<Exception> onLockLost);

      Task<ProcessLockHandoverResult> TryTakeProcessLockWithHandoverAsync(string lockName, string purpose, WaitTimeout timeout, Action<Exception> onLockLost, CancellationToken cancellationToken);

      Task<string?> FindProcessLockRequesterAsync(string lockName, CancellationToken cancellationToken);

      Task<string?> FindProcessLockHolderAsync(string lockName);

      Task<string> GetDatabaseDescriptionAsync();

      Task InitAsync();

      //todo: Removing an endpoint's storage = dropping its prefixed table-set and deleting its catalog entry (rejected while
      //its process lock is held). Increment 7 of the administration bus - see
      //src/Compze.Tessaging/dev_docs/TODO/tessaging-administration-bus.md - and awaits its first consumer.
   }

   public class ProcessLockHandoverResult(IAsyncDisposable? hold, TimeSpan? requestDuration)
   {
      internal IAsyncDisposable? Hold { get; } = hold;

      internal TimeSpan? RequestDuration { get; } = requestDuration;
   }

   public class EndpointCatalogEntry(string endpointName, EndpointId endpointId)
   {
      public string EndpointName { get; } = endpointName;
      internal EndpointId EndpointId { get; } = endpointId;
   }

   public static class EndpointCatalogDatabaseSchemaStrings
   {
      internal const string TableName = "EndpointCatalog";

      public const string EndpointName = "EndpointName"; //Not nameof so that code refactoring does not break storage
      public const string EndpointId = "EndpointId"; //Not nameof so that code refactoring does not break storage
      public const string CreatedUtc = "CreatedUtc"; //Not nameof so that code refactoring does not break storage
   }

   public static class InboxTessageDatabaseSchemaStrings
   {
      public const string GeneratedId = "GeneratedId"; //Not nameof so that code refactoring does not break storage
      public const string TypeId = "TypeId"; //Not nameof so that code refactoring does not break storage
      public const string TessageId = "TessageId"; //Not nameof so that code refactoring does not break storage
      public const string SenderEndpointId = "SenderEndpointId"; //Not nameof so that code refactoring does not break storage
      public const string DeliveryStreamSequenceNumber = "DeliveryStreamSequenceNumber"; //Not nameof so that code refactoring does not break storage
      public const string Body = "Body"; //Not nameof so that code refactoring does not break storage
      public const string Status = "Status"; //Not nameof so that code refactoring does not break storage
      public const string ExceptionCount = "ExceptionCount"; //Not nameof so that code refactoring does not break storage
      public const string ExceptionMessage = "ExceptionMessage"; //Not nameof so that code refactoring does not break storage
      public const string ExceptionType = "ExceptionType"; //Not nameof so that code refactoring does not break storage
      public const string ExceptionStackTrace = "ExceptionStackTrace"; //Not nameof so that code refactoring does not break storage
      public const string FailingDurationMilliseconds = "FailingTimeMilliseconds"; //Not nameof so that code refactoring does not break storage
      public const string MarkedFailedUtc = "MarkedFailedUtc"; //Not nameof so that code refactoring does not break storage
      public const string FailedWrappedTeventTypeId = "FailedWrappedTeventTypeId"; //Not nameof so that code refactoring does not break storage

      //The current attempt at a tommand with a non-transactional handler. NULL for every other tessage.
      public const string AttemptNumber = "AttemptNumber"; //Not nameof so that code refactoring does not break storage
      public const string AttemptGeneration = "AttemptGeneration"; //Not nameof so that code refactoring does not break storage
      public const string AttemptPhase = "AttemptPhase"; //Not nameof so that code refactoring does not break storage
      public const string RetryDueUtc = "RetryDueUtc"; //Not nameof so that code refactoring does not break storage
      public const string LastFailureUtc = "LastFailureUtc"; //Not nameof so that code refactoring does not break storage
      public const string LastFailureWasTimeout = "LastFailureWasTimeout"; //Not nameof so that code refactoring does not break storage
   }

   public static class TommandRunnerOwnershipSchemaStrings
   {
      public const string Slot = "Slot"; //Not nameof so that code refactoring does not break storage
      public const string StoreId = "StoreId"; //Not nameof so that code refactoring does not break storage
      public const string LockDomainId = "LockDomainId"; //Not nameof so that code refactoring does not break storage
      public const string Generation = "Generation"; //Not nameof so that code refactoring does not break storage
      public const string Location = "Location"; //Not nameof so that code refactoring does not break storage
      public const string MachineId = "MachineId"; //Not nameof so that code refactoring does not break storage
   }

   public static class InboxDeliveryStreamAdmissionsSchemaStrings
   {
      public const string SenderEndpointId = "SenderEndpointId"; //Not nameof so that code refactoring does not break storage
      public const string LastAdmittedSequenceNumber = "LastAdmittedSequenceNumber"; //Not nameof so that code refactoring does not break storage
   }

   public static class OutboxTessagesDatabaseSchemaStrings
   {
      public const string GeneratedId = "GeneratedId"; //Not nameof so that code refactoring does not break storage
      public const string TypeId = "TypeId"; //Not nameof so that code refactoring does not break storage
      public const string TessageId = "TessageId"; //Not nameof so that code refactoring does not break storage
      public const string SerializedTessage = "SerializedTessage"; //Not nameof so that code refactoring does not break storage
   }

   public static class OutboxTessageDispatchingTableSchemaStrings
   {
      public const string TessageId = "TessageId"; //Not nameof so that code refactoring does not break storage
      public const string EndpointId = "EndpointId"; //Not nameof so that code refactoring does not break storage
      public const string DeliveryStreamSequenceNumber = "DeliveryStreamSequenceNumber"; //Not nameof so that code refactoring does not break storage
      public const string IsReceived = "IsReceived"; //Not nameof so that code refactoring does not break storage
      public const string IsStranded = "IsStranded"; //Not nameof so that code refactoring does not break storage
      public const string RetryCount = "RetryCount"; //Not nameof so that code refactoring does not break storage
      public const string LastAttemptTime = "LastAttemptTime"; //Not nameof so that code refactoring does not break storage
      public const string FailureReason = "FailureReason"; //Not nameof so that code refactoring does not break storage
   }

   public static class OutboxDeliveryStreamCountersSchemaStrings
   {
      public const string EndpointId = "EndpointId"; //Not nameof so that code refactoring does not break storage
      public const string LastAssignedSequenceNumber = "LastAssignedSequenceNumber"; //Not nameof so that code refactoring does not break storage
   }

   public static class OutboxHeldTeventsSchemaStrings
   {
      public const string EndpointId = "EndpointId"; //Not nameof so that code refactoring does not break storage
      public const string TessageId = "TessageId"; //Not nameof so that code refactoring does not break storage
      public const string TypeClosureId = "TypeClosureId"; //Not nameof so that code refactoring does not break storage
   }

   public static class OutboxHeldTeventTypeClosuresSchemaStrings
   {
      public const string TypeClosureId = "TypeClosureId"; //Not nameof so that code refactoring does not break storage
      public const string TypeId = "TypeId"; //Not nameof so that code refactoring does not break storage
   }

   public static class PeersDatabaseSchemaStrings
   {
      public const string EndpointId = "EndpointId"; //Not nameof so that code refactoring does not break storage
   }

   public static class PeerHandledTessageTypesDatabaseSchemaStrings
   {
      public const string EndpointId = "EndpointId"; //Not nameof so that code refactoring does not break storage
      public const string HandledTessageType = "HandledTessageType"; //Not nameof so that code refactoring does not break storage
   }
}
