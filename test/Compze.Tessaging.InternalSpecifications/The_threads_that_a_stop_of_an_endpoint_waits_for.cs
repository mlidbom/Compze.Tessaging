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

///<summary>A stop waits for the send loops of an endpoint's connections and for its outbox's workers to end, and for the send loops of a<br/>
/// connection being installed to start. While other threads keep every processor busy, Windows gives a thread of lower than normal<br/>
/// priority a processor only every few seconds. Two send loops of such a priority, started one after the other, once took a forced<br/>
/// stop beyond its five seconds, in a test run of Cloyt.</summary>
///<remarks>A specification of internals, because a consumer can't see a thread's priority, and could see its effect only on a machine<br/>
/// with every processor busy, by waiting for seconds.</remarks>
public class The_threads_that_a_stop_of_an_endpoint_waits_for
{
   static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(60);

   [PCT] public async Task include_a_best_effort_send_loop_of_normal_priority() =>
      (await RunOnStartedSenderAsync(async (sender, receiverAddress) =>
      {
         var priority = NewResult();
         var posting = Posting.ForBestEffortTevents((_, _, _) => ReportPriority(priority));
         using var queues = CreateQueues(sender);
         await using var connection = DeliveryStreamConnection.New(sender, receiverAddress, posting, sender.ServiceLocator.Resolve<IEndpointInformationQueryTransport>(), queues);
         await connection.InitAsync(CancellationToken.None);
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
         var posting = Posting.ForExactlyOnceTessages((_, _, _) => ReportPriority(priority));
         var storage = sender.ServiceLocator.Resolve<Outbox.ITessageStorage>();
         using var queues = CreateQueues(sender);
         await using var connection = DeliveryStreamConnection.New(sender, receiverAddress, posting, sender.ServiceLocator.Resolve<IEndpointInformationQueryTransport>(), queues, storage);
         await connection.InitAsync(CancellationToken.None);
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
            DeletingReceived = () =>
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

   ///<summary>Reports the priority of the thread that posts: a send loop's own, on which it calls its poster.</summary>
   static Task ReportPriority(TaskCompletionSource<ThreadPriority> priority)
   {
      priority.TrySetResult(Thread.CurrentThread.Priority);
      return Task.CompletedTask;
   }

   static BestEffortTeventQueues CreateQueues(ExactlyOnceEndpoint sender) => new([], [], sender.ServiceLocator.Resolve<ITypeMap>(), new NullOpTessagesInFlightTracker());

   ///<summary>Runs <paramref name="specify"/> on a sender, with the address of a receiver that its own router doesn't discover, each in a host of its own.</summary>
   static async Task<TResult> RunOnStartedSenderAsync<TResult>(Func<ExactlyOnceEndpoint, Endpoints.Discovery.EndpointAddress, Task<TResult>> specify)
   {
      await using var sendersHost = MatrixEndpointHost.Create();
      await using var receiversHost = MatrixEndpointHost.Create();
      var sender = sendersHost.RegisterEndpoint(new Sender());
      var receiver = receiversHost.RegisterEndpoint(new Receiver());
      await Task.WhenAll(sendersHost.StartAsync(), receiversHost.StartAsync());
      return await specify(sender, receiver.Address!);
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
