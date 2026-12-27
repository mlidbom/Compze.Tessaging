using System.Threading.Channels;
using System.Transactions;
using Compze.Internals.Contracts;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.TransactionsBX;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Specifications.Administration.RemovedTypes;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Typermedia;
using Compze.Tests.AbstractionsOnlyTapi;
using Compze.UnitOfWork;
using Greeting = Compze.Tests.AbstractionsOnlyTapi.Greeting;
using GreetingTuery = Compze.Tests.AbstractionsOnlyTapi.GreetingTuery;

namespace Compze.Tessaging.Specifications.ExactlyOnce.RequiredPeers;

public abstract partial class RequiredPeerSpecification
{
   [Flags]
   public enum Subscriptions
   {
      Numbers = 1,

      Arrivals = 2,

      Departures = 4,

      Counts = 8
   }

   protected sealed class Peer
   {
      readonly Type _exclusiveTueryType;
      readonly Func<Peer, IExactlyOnceEndpointDeclaration> _createDeclaration;
      readonly IDependencyInjectionContainer _rootContainer;
      readonly Channel<string> _handled = Channel.CreateUnbounded<string>();
      readonly Channel<string> _handledBestEffort = Channel.CreateUnbounded<string>();
      ExactlyOnceEndpoint? _endpoint;

      internal Peer(EndpointId id, Type exclusiveTueryType, Func<Peer, IExactlyOnceEndpointDeclaration> createDeclaration, IDependencyInjectionContainer rootContainer)
      {
         Id = id;
         _exclusiveTueryType = exclusiveTueryType;
         _createDeclaration = createDeclaration;
         _rootContainer = rootContainer;
      }

      internal EndpointId Id { get; }
      internal Subscriptions Subscriptions { get; private set; }

      internal async Task StartAsync(Subscriptions subscriptions)
      {
         await StopAsync();
         Subscriptions = subscriptions;
         _endpoint = _createDeclaration(this).Build(_rootContainer.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
         await _endpoint.StartAsync();
      }

      internal async Task StopAsync()
      {
         if(_endpoint != null) await _endpoint.DisposeAsync();
         _endpoint = null;
      }

      internal ControlledEndpointDiscovery.Peer ToDiscoveryPeer() => new(_endpoint._assert().NotNull(), _exclusiveTueryType);

      internal Task<IReadOnlyList<string>> AwaitNextHandledAsync(int count) => AwaitNextAsync(_handled, count);

      internal Task<IReadOnlyList<string>> AwaitNextHandledBestEffortTeventsAsync(int count) => AwaitNextAsync(_handledBestEffort, count);

      static async Task<IReadOnlyList<string>> AwaitNextAsync(Channel<string> channel, int count)
      {
         using var timeout = new CancellationTokenSource(Timeout);
         var handled = new List<string>();
         while(handled.Count < count) handled.Add(await channel.Reader.ReadAsync(timeout.Token));
         return handled;
      }

      internal void RecordOnCommit(string tessage) => RecordOnCommit(_handled, tessage);
      internal void RecordBestEffortOnCommit(string tevent) => RecordOnCommit(_handledBestEffort, tevent);

      static void RecordOnCommit(Channel<string> channel, string tessage) => Transaction.Current!.OnCommittedSuccessfully(() => channel.Writer.TryWrite(tessage));
   }

   abstract class PeerDeclaration<TIdentity>(Peer peer) : ExactlyOnceEndpointDeclaration<TIdentity> where TIdentity : IEndpointIdentity
   {
      readonly Peer _peer = peer;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMappings(AvailableTypes.All);

      protected override void RegisterBestEffortTeventHandlers(IBestEffortTeventHandlerRegistrar handle)
      {
         if(_peer.Subscriptions.HasFlag(Subscriptions.Counts)) handle.ForTevent((ICountTevent.Published it) => _peer.RecordBestEffortOnCommit($"count {it.Number}"));
      }

      protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle)
      {
         if(_peer.Subscriptions.HasFlag(Subscriptions.Numbers)) handle.ForTevent((INumberTevent.Published it, IUnitOfWorkResolver _) => _peer.RecordOnCommit($"number {it.Number}"));
         if(_peer.Subscriptions.HasFlag(Subscriptions.Arrivals)) handle.ForTevent((IGuestTevent.Arrived it, IUnitOfWorkResolver _) => _peer.RecordOnCommit($"{it.Name} arrived"));
         if(_peer.Subscriptions.HasFlag(Subscriptions.Departures)) handle.ForTevent((IGuestTevent.Left it, IUnitOfWorkResolver _) => _peer.RecordOnCommit($"{it.Name} left"));
      }
   }
   sealed class BillingDeclaration(Peer peer) : PeerDeclaration<BillingDeclaration>(peer), IEndpointIdentity
   {
      public static string Name => "Billing";
      public static EndpointId Id { get; } = new(Guid.Parse("6d1e4c8a-93b7-4f25-a0c8-7e5b2d9f3a16"));

      readonly Peer _peer = peer;

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) =>
         handle.ForTommand((NumberedExactlyOnceTommand it, IUnitOfWorkResolver _) => _peer.RecordOnCommit($"tommand {it.Number}"));

      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle.ForTuery((GreetingTuery _) => new Greeting());
   }

   sealed class ShippingDeclaration(Peer peer) : PeerDeclaration<ShippingDeclaration>(peer), IEndpointIdentity
   {
      public static string Name => "Shipping";
      public static EndpointId Id { get; } = new(Guid.Parse("b84a2f57-1e6d-4c90-9f3b-c5d7081e4a29"));

      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle.ForTuery((AddTuery it) => new NumberResource { Value = it.Left + it.Right });
   }
}
