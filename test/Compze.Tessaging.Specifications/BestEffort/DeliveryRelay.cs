using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tessaging.Specifications.BestEffort;

abstract class DeliveryRelay : IAsyncDisposable
{
   internal enum Exchange { Other, Advertisement, BestEffortTevent, DeliveryStartedOrResumedNotice, SubscriberConfirmation, ExactlyOnceTessages }
   internal enum ExchangePhase { Request, Reply }
   readonly CancellationTokenSource _stopping = new();
   protected CancellationToken Stopping => _stopping.Token;
   readonly ConcurrentDictionary<(Exchange, ExchangePhase), Interruption> _interruptions = [];

   internal string? OmittedAdvertisementPart { get => _omittedAdvertisementPart; set => _omittedAdvertisementPart = value; }
   volatile string? _omittedAdvertisementPart;
   int _discoveryQueryCount;
   internal int DiscoveryQueryCount => Volatile.Read(ref _discoveryQueryCount);
   int _notificationExchangeCount;
   internal int NotificationExchangeCount => Volatile.Read(ref _notificationExchangeCount);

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

   protected async Task<EndpointAddress> AwaitDestinationAsync(CancellationToken cancellationToken)
   {
      _connected.TrySetResult();
      await _destinationSet.Task.WaitAsync(cancellationToken);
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

   protected void RecordForwardedDelivery(ExactlyOnceDelivery delivery) => _exactlyOnceDeliveries.Enqueue(delivery);
   internal abstract EndpointAddress Address { get; }
   internal static Task<DeliveryRelay> StartAsync(EndpointAddress destination) => Task.FromResult<DeliveryRelay>(new FramedDeliveryRelay(destination));

   internal static DeliveryRelay StartWithoutDestination() => new FramedDeliveryRelay(destination: null);

   protected static Exchange GetDiscoveryExchange(string wireType) =>
      wireType.Contains("e441c4e2-cc09-4331-9dd9-c9790e72987a", StringComparison.OrdinalIgnoreCase) ? Exchange.Advertisement
      : wireType.Contains("d25a885a-b70e-48f8-92a5-26a959890986", StringComparison.OrdinalIgnoreCase) ? Exchange.DeliveryStartedOrResumedNotice
      : wireType.Contains("d50306ec-267e-4af3-bb13-579fab51bfc9", StringComparison.OrdinalIgnoreCase) ? Exchange.SubscriberConfirmation
      : Exchange.Other;

   protected static string RemovePart(string reply, string part)
   {
      var incomplete = JsonNode.Parse(reply)!.AsObject();
      Xunit.Assert.True(incomplete.Remove(part), $"The answer has no part {part}.");
      return incomplete.ToJsonString();
   }

   internal Interruption Interrupt(Exchange exchange, ExchangePhase phase)
   {
      var interruption = new Interruption();
      _interruptions.AddOrUpdate((exchange, phase), interruption, (_, _) => throw new InvalidOperationException("An interruption is already pending."));
      return interruption;
   }

   protected async Task<bool> ShouldDropAsync(Exchange exchange, ExchangePhase phase, CancellationToken cancellationToken)
   {
      if(phase == ExchangePhase.Request && exchange is Exchange.DeliveryStartedOrResumedNotice or Exchange.SubscriberConfirmation)
         Interlocked.Increment(ref _notificationExchangeCount);
      if(phase == ExchangePhase.Request && exchange == Exchange.Advertisement) Interlocked.Increment(ref _discoveryQueryCount);
      return _interruptions.TryRemove((exchange, phase), out var interruption) && await interruption.ShouldDropAsync(cancellationToken);
   }

   internal sealed class Interruption
   {
      readonly TaskCompletionSource _arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
      readonly TaskCompletionSource<bool> _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
      internal Task Arrived => _arrived.Task.WaitAsync(BaselineTopology.WaitTimeout);
      internal void Drop() => _release.TrySetResult(true);
      internal void Forward() => _release.TrySetResult(false);
      internal async Task<bool> ShouldDropAsync(CancellationToken cancellationToken)
      {
         _arrived.TrySetResult();
         return await _release.Task.WaitAsync(cancellationToken);
      }
   }

   internal int ConnectionCountWhileBlocked => Volatile.Read(ref _connectionCountWhileBlocked);
   int _connectionCountWhileBlocked;

   volatile Blockade? _blockade;
   volatile CancellationTokenSource _connectionsCancellation = new();
   readonly List<CancellationTokenSource> _previousConnectionsCancellations = [];
   protected CancellationToken ConnectionsCancellationToken => _connectionsCancellation.Token;

   internal Blockade Block()
   {
      var blockade = new Blockade();
      _blockade = blockade;
      _connectionsCancellation.Cancel();
      return blockade;
   }

   internal void Unblock()
   {
      _previousConnectionsCancellations.Add(_connectionsCancellation); //Disposed only when the relay is, because a connection that has just been accepted may be about to read its token.
      _connectionsCancellation = new CancellationTokenSource();
      _blockade = null;
   }

   ///<summary>Closes every connection, and forwards the connections opened from now on to <paramref name="destination"/>,<br/>
   /// as if its process had got the address of the process that was the destination before.</summary>
   internal void SwitchTo(EndpointAddress destination)
   {
      Block().EndConnections();
      Destination = destination;
      Unblock();
   }

   ///<summary>Like <see cref="SwitchTo"/>, and holds the next discovery query until the returned interruption is released. Until<br/>
   /// then, no endpoint or client that knows the address identifies the process at <paramref name="destination"/>.</summary>
   internal Interruption SwitchToUnidentified(EndpointAddress destination)
   {
      var discoveryQuery = Interrupt(Exchange.Advertisement, ExchangePhase.Request);
      SwitchTo(destination);
      return discoveryQuery;
   }

   protected async Task<bool> AwaitEndOfBlockedConnectionAsync(CancellationToken stopping)
   {
      if(_blockade is not {} blockade) return false;
      Interlocked.Increment(ref _connectionCountWhileBlocked);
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
         _connectionsCancellation.Dispose();
         foreach(var cancellation in _previousConnectionsCancellations) cancellation.Dispose();
      }
   }

   protected abstract Task StopListeningAsync();
}
