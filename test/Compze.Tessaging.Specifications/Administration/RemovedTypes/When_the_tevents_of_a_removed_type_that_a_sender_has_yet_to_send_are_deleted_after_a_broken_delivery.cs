using System.Threading.Channels;
using Compze.DbPool;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Specifications.BestEffort;
using Compze.Tessaging.Specifications.ExactlyOnce;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Typermedia;
using Compze.Tests.AbstractionsOnlyTapi;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Compze.UnitOfWork;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.Specifications.Administration.RemovedTypes;

public abstract class When_the_tevents_of_a_removed_type_that_a_sender_has_yet_to_send_are_deleted_after_a_broken_delivery : UniversalTestBase
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(30);

   readonly DeliveryRelay.ExchangePhase _interruptionPhase;
   readonly bool _restartedReceiverHandlesDepartures;
   readonly Channel<string> _handled = Channel.CreateUnbounded<string>();
   IDependencyInjectionContainer _root = null!;

   IReadOnlyList<string> _handledBeforeDeletion = [];
   IReadOnlyList<string> _handledAfterDeletion = [];

   When_the_tevents_of_a_removed_type_that_a_sender_has_yet_to_send_are_deleted_after_a_broken_delivery(DeliveryRelay.ExchangePhase interruptionPhase, bool restartedReceiverHandlesDepartures)
   {
      _interruptionPhase = interruptionPhase;
      _restartedReceiverHandlesDepartures = restartedReceiverHandlesDepartures;
   }

   protected override async Task InitializeAsyncInternal()
   {
      var builder = TestEnv.DIContainer.CreateTestingContainerBuilder();
      builder.Registrar.RegisterMatrixDbPoolIfNeeded();
      await using var root = _root = builder.Build();
      var receiver = await StartReceiverAsync(handlesDepartures: true);
      await using var relay = await DeliveryRelay.StartAsync(receiver.Address!);

      await BreakDeliveryOfThreeTeventsAsync(receiver, relay);
      await receiver.DisposeAsync(); //Before the receiver stops, it handles what it has admitted.
      _handledBeforeDeletion = DrainHandled();

      await DeleteTeventsOfRemovedTypeAsync();

      await RestartBothAndPublishAsync(relay);
   }

   async Task BreakDeliveryOfThreeTeventsAsync(ExactlyOnceEndpoint receiver, DeliveryRelay relay)
   {
      using var discovery = new ControlledEndpointDiscovery();
      await using var sender = BuildSender(AvailableTypes.All, discovery);
      await StartAndDiscoverAsync(sender, discovery, receiver, relay);
      await DeliverAsync(sender, relay, new GuestArrived { Name = "Ada" });
      (await AwaitNextHandledAsync()).Must().Be("Ada");

      var broken = relay.Interrupt(DeliveryRelay.Exchange.ExactlyOnceTessages, _interruptionPhase);
      await PublishInUnitOfWorkAsync(sender, new NumberedExactlyOnceTevent(1), new GuestLeft { Name = "Ada left" }, new NumberedExactlyOnceTevent(2));
      await broken.Arrived;
      await sender.StopAsync();
      broken.Drop();
   }

   static async Task DeliverAsync(ExactlyOnceEndpoint sender, DeliveryRelay relay, ITevent tevent)
   {
      var admitted = relay.Interrupt(DeliveryRelay.Exchange.ExactlyOnceTessages, DeliveryRelay.ExchangePhase.Reply);
      await PublishInUnitOfWorkAsync(sender, tevent);
      await admitted.Arrived;
      admitted.Forward();
   }

   async Task DeleteTeventsOfRemovedTypeAsync()
   {
      await using var sender = BuildSender(AvailableTypes.Tapi);
      (await RejectedStart.CaptureAsync(() => sender.StartAsync())).ExecuteDeletionSqlAsOneCommand(_root.RootResolver.Resolve<IDbPool>().GetDatabase(Sender.Id.ToString()));
   }

   async Task RestartBothAndPublishAsync(DeliveryRelay relay)
   {
      await using var receiver = await StartReceiverAsync(_restartedReceiverHandlesDepartures);
      relay.Destination = receiver.Address!;
      using var discovery = new ControlledEndpointDiscovery();
      await using var sender = BuildSender(AvailableTypes.Tapi, discovery);
      await StartAndDiscoverAsync(sender, discovery, receiver, relay);
      await PublishInUnitOfWorkAsync(sender, new GuestArrived { Name = "Grace" });
      await PublishInUnitOfWorkAsync(sender, new GuestArrived { Name = "Hedy" });
      _handledAfterDeletion = await CollectHandledUntilAsync("Hedy", sender);
   }

   async Task<IReadOnlyList<string>> CollectHandledUntilAsync(string last, ExactlyOnceEndpoint sender)
   {
      var handled = new List<string>();
      while(handled.LastOrDefault() != last)
      {
         var next = AwaitNextHandledAsync();
         await await Task.WhenAny(next, sender.Stopped);
         handled.Add(await next);
      }

      return handled;
   }

   Task<string> AwaitNextHandledAsync() => _handled.Reader.ReadAsync().AsTask().WaitAsync(TestTimeout);

   IReadOnlyList<string> DrainHandled()
   {
      var handled = new List<string>();
      while(_handled.Reader.TryRead(out var tevent)) handled.Add(tevent);
      return handled;
   }

   async Task<ExactlyOnceEndpoint> StartReceiverAsync(bool handlesDepartures)
   {
      var receiver = new Receiver(_handled.Writer, handlesDepartures).Build(_root.CreateCloneContainerBuilder(), new DiscoveryEnvironment());
      await receiver.StartAsync();
      return receiver;
   }

   ExactlyOnceEndpoint BuildSender(AvailableTypes types, ControlledEndpointDiscovery? discovery = null) =>
      new Sender(types).Build(_root.CreateCloneContainerBuilder(), new DiscoveryEnvironment(discovery));

   static async Task StartAndDiscoverAsync(ExactlyOnceEndpoint sender, ControlledEndpointDiscovery discovery, ExactlyOnceEndpoint receiver, DeliveryRelay relay)
   {
      await sender.StartAsync();
      await discovery.DiscoverAsync(sender, new ControlledEndpointDiscovery.Peer(receiver, typeof(GreetingTuery), relay.Address));
   }

   static async Task PublishInUnitOfWorkAsync(ExactlyOnceEndpoint sender, params ITevent[] tevents) =>
      await sender.ServiceLocator.Resolve<IScopeFactory>().ExecuteUnitOfWorkAsync(async unitOfWork =>
      {
         foreach(var tevent in tevents) await unitOfWork.Resolve<IUnitOfWorkTeventPublisher>().PublishAsync(tevent);
      });

   public class and_the_receiver_had_admitted_them()
      : When_the_tevents_of_a_removed_type_that_a_sender_has_yet_to_send_are_deleted_after_a_broken_delivery(DeliveryRelay.ExchangePhase.Reply, restartedReceiverHandlesDepartures: true)
   {
      [PCT] public void the_receiver_handled_them_before_the_deletion() => _handledBeforeDeletion.Must().SequenceEqual(["tevent 1", "Ada left", "tevent 2"]);
      [PCT] public void the_receiver_handles_what_the_sender_publishes_afterwards_once_and_in_order_and_the_tevent_that_was_left_not_again() => _handledAfterDeletion.Must().SequenceEqual(["Grace", "Hedy"]);
   }

   public class and_the_receiver_had_not_received_them()
      : When_the_tevents_of_a_removed_type_that_a_sender_has_yet_to_send_are_deleted_after_a_broken_delivery(DeliveryRelay.ExchangePhase.Request, restartedReceiverHandlesDepartures: true)
   {
      [PCT] public void the_receiver_handled_none_of_them_before_the_deletion() => _handledBeforeDeletion.Must().BeEmpty();
      [PCT] public void the_receiver_handles_the_tevent_that_was_left_and_what_the_sender_publishes_afterwards_once_and_in_order() => _handledAfterDeletion.Must().SequenceEqual(["Ada left", "Grace", "Hedy"]);
   }

   public class and_the_receiver_had_admitted_them_and_the_sender_then_strands_the_tevent_between_them()
      : When_the_tevents_of_a_removed_type_that_a_sender_has_yet_to_send_are_deleted_after_a_broken_delivery(DeliveryRelay.ExchangePhase.Reply, restartedReceiverHandlesDepartures: false)
   {
      [PCT] public void the_receiver_handled_them_before_the_deletion() => _handledBeforeDeletion.Must().SequenceEqual(["tevent 1", "Ada left", "tevent 2"]);
      [PCT] public void the_receiver_handles_what_the_sender_publishes_afterwards_once_and_in_order() => _handledAfterDeletion.Must().SequenceEqual(["Grace", "Hedy"]);
   }

   sealed class Sender(AvailableTypes types) : ExactlyOnceEndpointDeclaration<Sender>, IEndpointIdentity
   {
      public static string Name => "SenderOfDeletedTevents";
      public static EndpointId Id { get; } = new(Guid.Parse("2f6d8b1c-90e4-4a57-8c3b-d17e5a0f9264"));

      readonly AvailableTypes _types = types;
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMappings(_types);
   }

   sealed class Receiver(ChannelWriter<string> handled, bool handlesDepartures) : ExactlyOnceEndpointDeclaration<Receiver>, IEndpointIdentity
   {
      public static string Name => "ReceiverOfDeletedTevents";
      public static EndpointId Id { get; } = new(Guid.Parse("b04e7f3a-1c62-4d98-a5e0-73f9c2d86b15"));

      readonly ChannelWriter<string> _handled = handled;
      readonly bool _handlesDepartures = handlesDepartures;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireMappings(AvailableTypes.All);
      protected override void RegisterTueryHandlers(ITueryHandlerRegistrar handle) => handle.ForTuery((GreetingTuery it) => new Greeting { Text = it.Name });

      protected override void RegisterExactlyOnceTeventHandlers(IExactlyOnceTeventHandlerRegistrar handle)
      {
         handle.ForTevent((IGuestTevent.Arrived it, IUnitOfWorkResolver _) => RecordAsync(it.Name))
               .ForTevent((INumberTevent.Published it, IUnitOfWorkResolver _) => RecordAsync($"tevent {it.Number}"));
         if(_handlesDepartures) handle.ForTevent((IGuestTevent.Left it, IUnitOfWorkResolver _) => RecordAsync(it.Name));
      }

      Task RecordAsync(string tevent)
      {
         _handled.TryWrite(tevent);
         return Task.CompletedTask;
      }
   }
}
