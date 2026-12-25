using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging.Specifications.BestEffort;

abstract class DeliveryRelay : IAsyncDisposable
{
   internal enum Exchange { Other, Advertisement, BestEffortTevent, DeliveryStartedOrResumedNotice, SubscriberConfirmation, ExactlyOnceTessages }
   internal enum At { Request, Reply }
   readonly CancellationTokenSource _stopping = new();
   protected CancellationToken Stopping => _stopping.Token;
   readonly ConcurrentDictionary<(Exchange, At), Interruption> _interruptions = [];

   internal string? PartMissingFromAnswers { get => _partMissingFromAnswers; set => _partMissingFromAnswers = value; }
   volatile string? _partMissingFromAnswers;
   int _discoveryQuestions;
   internal int DiscoveryQuestions => Volatile.Read(ref _discoveryQuestions);
   int _notificationExchanges;
   internal int NotificationExchanges => Volatile.Read(ref _notificationExchanges);

   internal EndpointAddress Destination
   {
      get => _destination!;
      set
      {
         _destination = value;
         _destinationSet.TrySetResult();
      }
   }
   volatile EndpointAddress? _destination;
   readonly TaskCompletionSource _destinationSet = new(TaskCreationOptions.RunContinuationsAsynchronously);
   readonly TaskCompletionSource _connected = new(TaskCreationOptions.RunContinuationsAsynchronously);

   internal Task Connected => _connected.Task.WaitAsync(BaselineTopology.WaitTimeout);

   protected async Task<EndpointAddress> AwaitDestinationAsync(CancellationToken connectionEnding)
   {
      _connected.TrySetResult();
      await _destinationSet.Task.WaitAsync(connectionEnding);
      return Destination;
   }

   private protected DeliveryRelay(EndpointAddress? destination)
   {
      if(destination != null) Destination = destination;
   }

   internal sealed class ExactlyOnceDelivery(Guid tessageId, long sequenceNumber, long declaredPredecessor)
   {
      internal Guid TessageId { get; } = tessageId;
      internal long SequenceNumber { get; } = sequenceNumber;
      internal long DeclaredPredecessor { get; } = declaredPredecessor;
   }

   readonly ConcurrentQueue<ExactlyOnceDelivery> _exactlyOnceDeliveries = new();

   internal IReadOnlyList<ExactlyOnceDelivery> ExactlyOnceDeliveries => [.._exactlyOnceDeliveries];

   protected void Forwarding(ExactlyOnceDelivery delivery) => _exactlyOnceDeliveries.Enqueue(delivery);
   internal abstract EndpointAddress Address { get; }
   internal static Task<DeliveryRelay> StartAsync(EndpointAddress destination) => Task.FromResult<DeliveryRelay>(new FramedDeliveryRelay(destination));

   internal static DeliveryRelay StartWithoutDestination() => new FramedDeliveryRelay(destination: null);

   protected static Exchange DiscoveryQuery(string wireType) =>
      wireType.Contains("e441c4e2-cc09-4331-9dd9-c9790e72987a", StringComparison.OrdinalIgnoreCase) ? Exchange.Advertisement
      : wireType.Contains("d25a885a-b70e-48f8-92a5-26a959890986", StringComparison.OrdinalIgnoreCase) ? Exchange.DeliveryStartedOrResumedNotice
      : wireType.Contains("d50306ec-267e-4af3-bb13-579fab51bfc9", StringComparison.OrdinalIgnoreCase) ? Exchange.SubscriberConfirmation
      : Exchange.Other;

   protected static string RemovePart(string answer, string part)
   {
      var incomplete = JsonNode.Parse(answer)!.AsObject();
      Xunit.Assert.True(incomplete.Remove(part), $"The answer has no part {part}.");
      return incomplete.ToJsonString();
   }

   internal Interruption Interrupt(Exchange exchange, At at)
   {
      var interruption = new Interruption();
      _interruptions.AddOrUpdate((exchange, at), interruption, (_, _) => throw new InvalidOperationException("An interruption is already pending."));
      return interruption;
   }

   protected async Task<bool> DropAsync(Exchange exchange, At at, CancellationToken connectionEnding)
   {
      if(at == At.Request && exchange is Exchange.DeliveryStartedOrResumedNotice or Exchange.SubscriberConfirmation)
         Interlocked.Increment(ref _notificationExchanges);
      if(at == At.Request && exchange == Exchange.Advertisement) Interlocked.Increment(ref _discoveryQuestions);
      return _interruptions.TryRemove((exchange, at), out var interruption) && await interruption.ShouldDropAsync(connectionEnding);
   }

   internal sealed class Interruption
   {
      readonly TaskCompletionSource _arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
      readonly TaskCompletionSource<bool> _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
      internal Task Arrived => _arrived.Task.WaitAsync(BaselineTopology.WaitTimeout);
      internal void Drop() => _release.TrySetResult(true);
      internal void Forward() => _release.TrySetResult(false);
      internal async Task<bool> ShouldDropAsync(CancellationToken connectionEnding)
      {
         _arrived.TrySetResult();
         return await _release.Task.WaitAsync(connectionEnding);
      }
   }

   internal int ConnectionsWhileBlocked => Volatile.Read(ref _connectionsWhileBlocked);
   int _connectionsWhileBlocked;

   volatile Blockade? _blockade;
   volatile CancellationTokenSource _connectionsEnding = new();
   readonly List<CancellationTokenSource> _endedConnections = [];
   protected CancellationToken ConnectionsEnding => _connectionsEnding.Token;

   internal Blockade Block()
   {
      var blockade = new Blockade();
      _blockade = blockade;
      _connectionsEnding.Cancel();
      return blockade;
   }

   internal void Unblock()
   {
      _endedConnections.Add(_connectionsEnding); //Disposed with the relay: a connection just accepted may be about to read its token.
      _connectionsEnding = new CancellationTokenSource();
      _blockade = null;
   }

   protected async Task<bool> AwaitEndOfBlockedConnectionAsync(CancellationToken stopping)
   {
      if(_blockade is not {} blockade) return false;
      Interlocked.Increment(ref _connectionsWhileBlocked);
      await blockade.HoldConnectionAsync(stopping);
      return true;
   }

   internal sealed class Blockade
   {
      readonly TaskCompletionSource _connectionHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);
      readonly TaskCompletionSource _connectionsEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);

      internal Task ConnectionHeld => _connectionHeld.Task.WaitAsync(BaselineTopology.WaitTimeout);
      internal void EndConnections() => _connectionsEnded.TrySetResult();

      internal async Task HoldConnectionAsync(CancellationToken stopping)
      {
         _connectionHeld.TrySetResult();
         await _connectionsEnded.Task.WaitAsync(stopping);
      }
   }

   bool _disposed;
   public async ValueTask DisposeAsync()
   {
      if(Interlocked.Exchange(ref _disposed, true)) return;
      await _stopping.CancelAsync();
      try { await StopListeningAsync(); }
      finally
      {
         _stopping.Dispose();
         _connectionsEnding.Dispose();
         foreach(var ended in _endedConnections) ended.Dispose();
      }
   }

   protected abstract Task StopListeningAsync();
}
