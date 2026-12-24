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

///<summary>The Sender's registry lists one process of the receiver at two addresses, as a registry of fixed addresses does that has both the name of the receiver's machine and its<br/>
/// IP address. The Sender sends it only exactly-once tevents: no call shows whether the process can be reached.</summary>
public class When_a_receiver_is_listed_at_two_addresses : RedeployedReceiverSpecification
{
   readonly FakeTimeProvider _registryClock = new();
   readonly SubscribedReceiver _receiver = new();
   readonly List<IAsyncDisposable> _disposables = [];
   ControlledEndpointDiscovery _discovery = null!;
   ExactlyOnceEndpoint _sending = null!;
   DeliveryRelay _first = null!;
   DeliveryRelay _second = null!;
   IReadOnlyList<DeliveryRelay> Relays => [_first, _second];

   protected override async Task InitializeAsyncInternal()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      var root = builder.Build();
      _disposables.Insert(0, root);
      _discovery = new ControlledEndpointDiscovery(_registryClock);

      var receiving = _receiver.Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
      _disposables.Insert(0, receiving);
      await receiving.StartAsync();
      _first = await DeliveryRelay.StartAsync(receiving.Address!);
      _second = await DeliveryRelay.StartAsync(receiving.Address!);

      _sending = new Sender().Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment(_discovery));
      _disposables.Insert(0, _sending);
      await _sending.StartAsync();
      //Announced under another id, since the registry lists only one address for each.
      _discovery.Registry.AnnounceEndpointAddress(EndpointId.New(), _second.Address);
      await _discovery.DiscoverAsync(_sending, new ControlledEndpointDiscovery.Peer(receiving, typeof(AddTuery), _first.Address));
   }

   protected override async Task DisposeAsyncInternal()
   {
      foreach(var disposable in _disposables) await disposable.DisposeAsync();
      foreach(var relay in Relays) await relay.DisposeAsync();
      _discovery.Dispose();
   }

   Task PublishAsync(int number) => _sending.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(new NumberedExactlyOnceTevent(number));

   ///<summary>Has the Sender reconcile its connections with its registry, as it does every second, until <paramref name="condition"/> holds.</summary>
   async Task ReconcileUntilAsync(Func<bool> condition)
   {
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
      while(!condition())
      {
         _registryClock.Advance(TimeSpan.FromSeconds(1));
         await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);
      }
   }

   [PCT] public async Task the_sender_stays_connected_at_one_of_them_so_every_tevent_goes_there()
   {
      for(var number = 1; number <= 5; number++)
      {
         var questionsBefore = Relays.Sum(it => it.DiscoveryQuestions);
         await ReconcileUntilAsync(() => Relays.Sum(it => it.DiscoveryQuestions) > questionsBefore);
         await PublishAsync(number);
         (await _receiver.NextCommitAsync()).Must().Be(number);
      }

      Relays.Count(it => it.ExactlyOnceDeliveries.Count > 0).Must().Be(1);
   }

   [PCT] public async Task the_sender_delivers_at_the_other_once_the_process_cannot_be_reached_where_it_is_connected()
   {
      await PublishAsync(1);
      (await _receiver.NextCommitAsync()).Must().Be(1);
      var connected = Relays.Single(it => it.ExactlyOnceDeliveries.Count > 0);
      await connected.DisposeAsync(); //Nothing listens there any more, though the registry still lists it.

      await PublishAsync(2);
      var handled = _receiver.NextCommitAsync();
      await ReconcileUntilAsync(() => handled.IsCompleted);
      (await handled).Must().Be(2);
      Relays.Single(it => it != connected).ExactlyOnceDeliveries.Count.Must().Be(1);
   }
}
