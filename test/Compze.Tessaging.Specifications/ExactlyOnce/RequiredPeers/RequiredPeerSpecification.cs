using Compze.Internals.Contracts;
using Compze.DbPool;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Internals.Testing.Utilities.Awaiting;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Specifications.Administration.RemovedTypes;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Tests.AbstractionsOnlyTapi;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Clock;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.Sql;
using Compze.TypeIdentifiers;
using Compze.Underscore;
using Compze.UnitOfWork;
using GreetingTuery = Compze.Tests.AbstractionsOnlyTapi.GreetingTuery;

namespace Compze.Tessaging.Specifications.ExactlyOnce.RequiredPeers;

public abstract partial class RequiredPeerSpecification : UniversalTestBase
{
   static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

   readonly IDependencyInjectionContainer _rootContainer = TestEnv.DIContainer.CreateTestingContainerBuilder()
                                                                  ._mutate(it => it.Registrar.RegisterMatrixDbPoolIfNeeded())
                                                                  .Build();

   readonly RunningFakeTimeProvider _shopClock = new();
   ControlledEndpointDiscovery? _discovery;
   ExactlyOnceEndpoint? _shop;

   protected RequiredPeerSpecification()
   {
      Billing = new Peer(BillingDeclaration.Id, typeof(GreetingTuery), peer => new BillingDeclaration(peer), _rootContainer);
      Shipping = new Peer(ShippingDeclaration.Id, typeof(AddTuery), peer => new ShippingDeclaration(peer), _rootContainer);
   }

   protected Peer Billing { get; }
   protected Peer Shipping { get; }

   protected virtual void DeclareShop(ExactlyOnceEndpointBuilder shop) {}

   protected ExactlyOnceEndpoint Shop => _shop._assert().NotNull();
   protected IReservedDatabase ShopDatabase => _rootContainer.RootResolver.Resolve<IDbPool>().GetDatabase(ShopDeclaration.Id.ToString());

   protected Task StartShopAsync(params IReadOnlyList<Peer> requiredPeers) => StartShopAsync(AvailableTypes.All, requiredPeers);

   protected Task StartShopAsync(AvailableTypes types, params IReadOnlyList<Peer> requiredPeers) => StartShopAsync(types, _rootContainer.CreateCloneContainerBuilder(), requiredPeers);

   protected Task StartShopAsync(ITypeMap typeMap, params IReadOnlyList<Peer> requiredPeers) =>
      StartShopAsync(AvailableTypes.All, _rootContainer.CreateCloneContainerBuilder()._mutate(it => it.Registrar.Register(Singleton.For<ITypeMap>().Instance(typeMap))), requiredPeers);

   async Task StartShopAsync(AvailableTypes types, IContainerBuilder containerBuilder, IReadOnlyList<Peer> requiredPeers)
   {
      await StopShopAsync();
      _discovery = new ControlledEndpointDiscovery();
      _shop = new ShopDeclaration(types, _shopClock, [..requiredPeers.Select(it => it.Id)], DeclareShop).Build(containerBuilder, new DiscoveryEnvironment(_discovery));
      await _shop.StartAsync();
   }

   protected async Task StopShopAsync()
   {
      if(_shop != null) await _shop.DisposeAsync();
      _shop = null;
      _discovery?.Dispose();
      _discovery = null;
   }

   protected Task DiscoverAsync(params Peer[] peers) => _discovery._assert().NotNull().DiscoverAsync(Shop, [..peers.Select(it => it.ToDiscoveryPeer())]);

   protected void Announce(Peer peer)
   {
      var discovered = peer.ToDiscoveryPeer();
      _discovery._assert().NotNull().Registry.AnnounceEndpointAddress(discovered.Id, discovered.Address);
   }

   protected async Task StopOnDatabaseFailureAsync(Func<string, bool> matches, Func<Task> act)
   {
      using var failure = InjectedDatabaseCommandFailure.FailNextCommand(ShopDatabase, matches);
      await act();
      await failure.Injected.WaitAsync(Timeout);
      await Shop.Stopped.WaitAsync(Timeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
      Shop.Stopped.IsFaulted.Must().BeTrue();
   }

   protected async Task PublishAsync(params ITevent[] tevents)
   {
      foreach(var tevent in tevents) await Shop.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(tevent);
   }

   protected async Task PublishInUnitOfWorkAsync(params IReadOnlyList<ITevent> tevents) =>
      await Shop.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWorkAsync(async unitOfWork =>
      {
         foreach(var tevent in tevents) await unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(tevent);
      });

   protected async Task SendAsync(IExactlyOnceTommand tommand) => await Shop.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(tommand);

   protected Task AwaitDeliveriesNumberedAsync(Peer peer) => ShopDatabase.PollAwaitAsync(it => it.ReadDeliveriesTo(peer.Id).All(delivery => char.IsAsciiDigit(delivery[0])));

   protected Task AwaitDeliveriesRemainingAfterCleanupAsync(Peer peer, params IReadOnlyList<string> expected) => ShopDatabase.AwaitDeliveriesRemainingAfterCleanupAsync(peer.Id, _shopClock, expected);

   protected static NumberedExactlyOnceTevent Number(int number) => new(number);

   protected static CountedPublication Count(int number) => new() { Number = number };

   protected static GuestArrived Arrival(string name) => new() { Name = name };
   protected static GuestLeft Departure(string name) => new() { Name = name };

   protected override async Task DisposeAsyncInternal()
   {
      try
      {
         await StopShopAsync();
         await Billing.StopAsync();
         await Shipping.StopAsync();
      }
      finally
      {
         await _rootContainer.DisposeAsync();
         _shopClock.Dispose();
      }
   }

   sealed class ShopDeclaration(AvailableTypes types, TimeProvider clock, IReadOnlyList<EndpointId> requiredPeers, Action<ExactlyOnceEndpointBuilder> additionalConfiguration) : ExactlyOnceEndpointDeclaration<ShopDeclaration>, IEndpointIdentity
   {
      public static string Name => "Shop";
      public static EndpointId Id { get; } = new(Guid.Parse("0f3b7a9d-5c42-4e1b-8d76-2a9c4f1e6b03"));

      readonly AvailableTypes _types = types;
      readonly TimeProvider _clock = clock;
      readonly Action<ExactlyOnceEndpointBuilder> _additionalConfiguration = additionalConfiguration;

      protected override IReadOnlyList<EndpointId> RequiredPeers { get; } = requiredPeers;
      protected override void Declare(ExactlyOnceEndpointBuilder endpoint) => _additionalConfiguration(endpoint);

      protected override void RegisterComponents(IComponentRegistrar registrar)
      {
         registrar.RequireMappings(_types);
         registrar.Register(Singleton.For<TimeProvider>().Instance(_clock));
      }
   }
}
