using Compze.DependencyInjection;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Microsoft.Extensions.Time.Testing;

namespace Compze.Tessaging.Specifications.ExactlyOnce;

public class When_a_receiver_is_listed_at_two_addresses : RedeployedReceiverSpecification
{
   readonly SubscribedReceiver _receiver = new();
   readonly List<IAsyncDisposable> _disposables = [];
   ControlledEndpointDiscovery _discovery = null!;
   ExactlyOnceEndpoint _senderEndpoint = null!;
   DeliveryRelay _first = null!;
   DeliveryRelay _second = null!;
   IReadOnlyList<DeliveryRelay> Relays => [_first, _second];

   protected override async Task InitializeAsyncInternal()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      var root = builder.Build();
      _disposables.Insert(0, root);
      _discovery = new ControlledEndpointDiscovery(new FakeTimeProvider());

      var receiverEndpoint = _receiver.Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
      _disposables.Insert(0, receiverEndpoint);
      await receiverEndpoint.StartAsync();
      _first = await DeliveryRelay.StartAsync(receiverEndpoint.Address!);
      _second = await DeliveryRelay.StartAsync(receiverEndpoint.Address!);

      _senderEndpoint = new Sender().Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment(_discovery));
      _disposables.Insert(0, _senderEndpoint);
      await _senderEndpoint.StartAsync();
      //Announced under another id, because the registry lists only one address for each id.
      _discovery.Registry.AnnounceEndpointAddress(EndpointId.New(), _second.Address);
      await _discovery.ReconcileUntilCompletedAsync(_discovery.DiscoverAsync(_senderEndpoint, new ControlledEndpointDiscovery.Peer(receiverEndpoint, typeof(AddTuery), _first.Address)));
   }

   protected override async Task DisposeAsyncInternal()
   {
      foreach(var disposable in _disposables) await disposable.DisposeAsync();
      foreach(var relay in Relays) await relay.DisposeAsync();
      _discovery.Dispose();
   }

   Task PublishAsync(int number) => _senderEndpoint.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(new NumberedExactlyOnceTevent(number));

   [PCT] public async Task the_sender_stays_connected_at_one_of_them_so_every_tevent_goes_there()
   {
      for(var number = 1; number <= 5; number++)
      {
         var previousQueryCount = Relays.Sum(it => it.DiscoveryQueryCount);
         await _discovery.ReconcileUntilAsync(() => Relays.Sum(it => it.DiscoveryQueryCount) > previousQueryCount);
         await PublishAsync(number);
         (await _receiver.AwaitNextCommitAsync()).Must().Be(number);
      }

      Relays.Count(it => it.ExactlyOnceDeliveries.Count > 0).Must().Be(1);
   }

   [PCT] public async Task the_sender_delivers_at_the_other_once_the_process_cannot_be_reached_where_it_is_connected()
   {
      await PublishAsync(1);
      (await _receiver.AwaitNextCommitAsync()).Must().Be(1);
      var connected = Relays.Single(it => it.ExactlyOnceDeliveries.Count > 0);
      await connected.DisposeAsync(); //Nothing listens at the address any more, although the registry still lists it.

      await PublishAsync(2);
      var handled = _receiver.AwaitNextCommitAsync();
      await _discovery.ReconcileUntilCompletedAsync(handled);
      (await handled).Must().Be(2);
      Relays.Single(it => it != connected).ExactlyOnceDeliveries.Count.Must().Be(1);
   }
}
