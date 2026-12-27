using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageBus._private;
using Compze.Tessaging.TessageBus._private.BestEffortDelivery;
using Compze.Tessaging.TessageBus._private.Outbox;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._private.SystemBX.ThreadingBX;
using Compze.Tessaging._private.TessagesInFlight;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tests.Infrastructure.XUnit;
using Compze.TypeIdentifiers;
using static Compze.Must.MustActions;

namespace Compze.Tessaging.InternalSpecifications;

public class The_threads_that_a_stop_of_an_endpoint_waits_for
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(60);

   [PCT] public async Task include_a_best_effort_send_loop_of_normal_priority() =>
      (await RunOnStartedSenderAsync(async (sender, receiverAddress) =>
      {
         var priority = NewResult();
         var poster = CallbackTransportMessagePoster.ForBestEffortTevents((_, _, _) => ReportPriority(priority));
         using var queues = CreateQueues(sender);
         await using var connection = await DeliveryStreamConnection.CreateAsync(sender, receiverAddress, poster, sender.ServiceLocator.Resolve<IEndpointInformationQueryTransport>(), queues);
         connection.StartDelivery();
         var queue = queues.GetOrCreateQueue(Receiver.Id);
         queue.TryReserveSlot().Must().BeTrue();
         queue.Commit(queue.EnqueueReservedTevent(TransportTessage.Outgoing.Create(PublisherTevent.WrapTevent(new SequencedBestEffortTevent()), TessageId.New(), sender.ServiceLocator.Resolve<ITypeMap>(), sender.ServiceLocator.Resolve<TessagingSerializer>()))!);
         return await priority.Task.WaitAsync(TestTimeout);
      })).Must().Be(ThreadPriority.Normal);

   [PCT] public async Task include_an_exactly_once_send_loop_of_normal_priority() =>
      (await RunOnStartedSenderAsync(async (sender, receiverAddress) =>
      {
         var priority = NewResult();
         var poster = CallbackTransportMessagePoster.ForExactlyOnceTessages((_, _, _) => ReportPriority(priority));
         var storage = sender.ServiceLocator.Resolve<Outbox.ITessageStorage>();
         using var queues = CreateQueues(sender);
         await using var connection = await DeliveryStreamConnection.CreateAsync(sender, receiverAddress, poster, sender.ServiceLocator.Resolve<IEndpointInformationQueryTransport>(), queues, storage);
         connection.StartDelivery();
         var tommand = new OrderedTommand();
         var unnumbered = storage.CreateWireRepresentation(tommand, tommand.Id);
         connection.EnqueueForExactlyOnceDelivery(new TransportTessage.Outgoing(unnumbered.Type, unnumbered.Body, unnumbered.TessageId, deliveryStreamSequenceNumber: 1));
         return await priority.Task.WaitAsync(TestTimeout);
      })).Must().Be(ThreadPriority.Normal);

   [PCT] public async Task include_an_outbox_cleanup_of_normal_priority() =>
      (await RunOnStartedSenderAsync(async (sender, _) =>
      {
         var priority = NewResult();
         var storage = new OutboxStorage(sender.ServiceLocator.Resolve<Outbox.ITessageStorage>())
         {
            DeleteReceivedOverride = () =>
            {
               priority.TrySetResult(Thread.CurrentThread.Priority);
               return Task.FromResult(0);
            }
         };
         using var cleanup = new Outbox.Cleanup(storage, sender.ServiceLocator.Resolve<ITaskRunner>(), TimeProvider.System);
         cleanup.Start();
         cleanup.RequestCleanup(Receiver.Id);
         try { return await priority.Task.WaitAsync(TestTimeout); }
         finally { await cleanup.StopAsync(); }
      })).Must().Be(ThreadPriority.Normal);

   [PCT] public async Task cannot_be_started_with_a_lower_priority() =>
      await RunOnStartedSenderAsync(async (sender, _) =>
         await InvokingAsync(() => sender.ServiceLocator.Resolve<ITaskRunner>().RunOnNamedThreadAsync("LowerPriority", () => {}, ThreadPriority.BelowNormal)).Must().ThrowAsync<ArgumentException>());

   static TaskCompletionSource<ThreadPriority> NewResult() => new(TaskCreationOptions.RunContinuationsAsynchronously);

   static Task ReportPriority(TaskCompletionSource<ThreadPriority> priority)
   {
      priority.TrySetResult(Thread.CurrentThread.Priority);
      return Task.CompletedTask;
   }

   static BestEffortTeventQueues CreateQueues(ExactlyOnceEndpoint sender) => new([], [], sender.ServiceLocator.Resolve<ITypeMap>(), new NullOpTessagesInFlightTracker());

   static async Task<TResult> RunOnStartedSenderAsync<TResult>(Func<ExactlyOnceEndpoint, Endpoints.Discovery.EndpointAddress, Task<TResult>> action)
   {
      await using var senderHost = MatrixEndpointHost.Create();
      await using var receiverHost = MatrixEndpointHost.Create();
      var sender = senderHost.RegisterEndpoint(new Sender());
      var receiver = receiverHost.RegisterEndpoint(new Receiver());
      await Task.WhenAll(senderHost.StartAsync(), receiverHost.StartAsync());
      return await action(sender, receiver.Address!);
   }

   sealed class Sender : ExactlyOnceEndpointDeclaration<Sender>, IEndpointIdentity
   {
      public static string Name => "StopThreadsSender";
      public static EndpointId Id { get; } = new(Guid.Parse("7d0b9c1e-52f4-4a86-b3d7-1e6a8f94c025"));
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();
   }

   sealed class Receiver : ExactlyOnceEndpointDeclaration<Receiver>, IEndpointIdentity
   {
      public static string Name => "StopThreadsReceiver";
      public static EndpointId Id { get; } = new(Guid.Parse("c35e8a70-1f9b-4d62-8e04-b9d2713fa6c8"));
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();
   }
}
