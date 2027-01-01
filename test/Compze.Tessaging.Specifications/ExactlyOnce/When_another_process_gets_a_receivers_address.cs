using System.Threading.Channels;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.Typermedia;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.Typermedia;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.ExactlyOnce;

///<summary>The address that the Sender knows is a relay's. The relay first leads to the Receiver, and then to the other<br/>
/// process, as if the operating system had given it the Receiver's port. The Sender has not identified the other process<br/>
/// yet: the relay holds the query with which the Sender asks the address again which endpoint listens there.</summary>
public abstract class When_another_process_gets_a_receivers_address : RedeployedReceiverSpecification
{
   readonly List<IAsyncDisposable> _disposables = [];
   readonly SubscribedReceiver _receiver = new();
   readonly ControlledEndpointDiscovery _discovery = new(new FakeTimeProvider());
   ExactlyOnceEndpoint _receiverEndpoint = null!;
   ExactlyOnceEndpoint _senderEndpoint = null!;
   DeliveryRelay _relay = null!;
   DeliveryRelay.Interruption _repeatedQuery = null!;

   IDependencyInjectionContainer CreateRootContainer()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      return Own(builder.Build());
   }

   T Own<T>(T disposable) where T : IAsyncDisposable
   {
      _disposables.Insert(0, disposable);
      return disposable;
   }

   async Task<ExactlyOnceEndpoint> StartAsync(ExactlyOnceEndpoint endpoint)
   {
      await Own(endpoint).StartAsync();
      return endpoint;
   }

   private protected abstract Task<ExactlyOnceEndpoint> StartOtherProcessAsync();

   private protected abstract ChannelReader<int> HandledByOtherProcess { get; }

   protected override async Task InitializeAsyncInternal()
   {
      await StartReceiverAndConnectSenderAsync();
      await SwitchAddressToOtherProcessAsync();
      await SendTessagesToReceiverAsync();
      await AwaitRepeatedQueryAsync();
   }

   async Task StartReceiverAndConnectSenderAsync()
   {
      var root = CreateRootContainer();
      _receiverEndpoint = await StartAsync(_receiver.Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment()));
      _relay = await DeliveryRelay.StartAsync(_receiverEndpoint.Address!);
      _senderEndpoint = await StartAsync(new Sender().Build(root.CreateCloneContainerBuilder(), new DiscoveryEnvironment(_discovery)));
      await _discovery.ReconcileUntilCompletedAsync(_discovery.DiscoverAsync(_senderEndpoint, new ControlledEndpointDiscovery.Peer(_receiverEndpoint, typeof(AddTuery), _relay.Address)));
   }

   async Task SwitchAddressToOtherProcessAsync()
   {
      var otherEndpoint = await StartOtherProcessAsync();
      _repeatedQuery = _relay.SwitchToUnidentified(otherEndpoint.Address!);
   }

   async Task SendTessagesToReceiverAsync()
   {
      await _senderEndpoint.ServiceLocator.Resolve<IIndependentTommandSender>().SendAsync(new NumberedExactlyOnceTommand(1)); //The first tessage in the Sender's delivery stream to the Receiver, which an inbox that has received nothing from the Sender admits.
      await _senderEndpoint.ServiceLocator.Resolve<IIndependentTeventPublisher>().PublishAsync(new NumberedExactlyOnceTevent(2));
   }

   async Task AwaitRepeatedQueryAsync()
   {
      var addressQueriedAgain = _repeatedQuery.Arrived;
      await _discovery.ReconcileUntilAsync(() => addressQueriedAgain.IsCompleted || HandledByOtherProcess.Count > 0);
   }

   void AssertOtherProcessReceivesNothing()
   {
      HandledByOtherProcess.Count.Must().Be(0);
      _relay.ExactlyOnceDeliveries.Must().BeEmpty();
   }

   async Task AssertOnlyReceiverHandlesBothInOrderAsync()
   {
      HandledByOtherProcess.Count.Must().Be(0);
      var handledByReceiver = new List<int>();
      for(var tessage = 0; tessage < 2; tessage++) handledByReceiver.Add(await _receiver.AwaitNextCommitAsync());
      handledByReceiver.Must().SequenceEqual([1, 2]);
      HandledByOtherProcess.Count.Must().Be(0);
   }

   protected override async Task DisposeAsyncInternal()
   {
      foreach(var disposable in _disposables) await disposable.DisposeAsync();
      if(_relay != null!) await _relay.DisposeAsync();
      _discovery.Dispose();
   }

   public class that_is_another_endpoint : When_another_process_gets_a_receivers_address
   {
      readonly OtherReceiver _other = new();
      ExactlyOnceEndpoint _otherEndpoint = null!;

      private protected override ChannelReader<int> HandledByOtherProcess => _other.Commits;
      private protected override async Task<ExactlyOnceEndpoint> StartOtherProcessAsync() => _otherEndpoint = await StartAsync(_other.Build(CreateRootContainer().CreateCloneContainerBuilder(), new DiscoveryEnvironment()));

      [PCT] public void it_receives_none_of_the_receivers_tessages() => AssertOtherProcessReceivesNothing();

      public class and_the_sender_then_identifies_it : that_is_another_endpoint
      {
         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            //Both are listed at the address, as when the other process starts before the registry has removed the Receiver, whose process has crashed.
            _discovery.Registry.AnnounceEndpointAddress(OtherReceiver.Id, _relay.Address);
            _repeatedQuery.Forward();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await _discovery.ReconcileUntilCompletedAsync(_senderEndpoint.AwaitReadinessAsync(ReadinessTypes.From(typeof(NumberTuery)), timeout.Token));
         }

         [PCT] public async Task the_sender_has_no_connection_to_the_receiver_any_more() =>
            (await ControlledEndpointDiscovery.HasRouteAsync(_senderEndpoint, typeof(AddTuery), CancellationToken.None)).Must().BeFalse();

         [PCT] public async Task the_receiver_gets_its_tessages_in_order_once_the_sender_has_discovered_it_at_another_address()
         {
            await _discovery.ReconcileUntilCompletedAsync(_discovery.DiscoverAsync(_senderEndpoint,
                                                                                   new ControlledEndpointDiscovery.Peer(_otherEndpoint, typeof(NumberTuery), _relay.Address),
                                                                                   new ControlledEndpointDiscovery.Peer(_receiverEndpoint, typeof(AddTuery))));
            await AssertOnlyReceiverHandlesBothInOrderAsync();
         }
      }
   }

   public class that_is_another_instance_of_the_receiver : When_another_process_gets_a_receivers_address
   {
      readonly SubscribedReceiver _other = new();

      private protected override ChannelReader<int> HandledByOtherProcess => _other.Commits;

      //It has a domain database of its own, because an exactly-once endpoint can run in only one process for each domain database.
      private protected override Task<ExactlyOnceEndpoint> StartOtherProcessAsync() => StartAsync(_other.Build(CreateRootContainer().CreateCloneContainerBuilder(), new DiscoveryEnvironment()));

      [PCT] public void it_receives_none_of_the_receivers_tessages_while_the_sender_has_not_identified_it() => AssertOtherProcessReceivesNothing();

      [PCT] public async Task the_receiver_gets_them_in_order_when_the_address_leads_to_it_again()
      {
         _relay.SwitchTo(_receiverEndpoint.Address!);
         await AssertOnlyReceiverHandlesBothInOrderAsync();
      }
   }

   private protected sealed class OtherReceiver : ReceiverDeclaration<OtherReceiver>, IEndpointIdentity
   {
      public static string Name => nameof(OtherReceiver);
      public static EndpointId Id { get; } = new(Guid.Parse("c5d2f6e1-8a47-4b03-9e1c-7f60a3b8d254"));

      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle.ForTuery((NumberTuery _) => new NumberResource());
      protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle) =>
         handle.ForTevent((INumberTevent.Published it, UnitOfWork.IUnitOfWorkResolver _) => RecordOnCommit(it.Number));
   }
}
