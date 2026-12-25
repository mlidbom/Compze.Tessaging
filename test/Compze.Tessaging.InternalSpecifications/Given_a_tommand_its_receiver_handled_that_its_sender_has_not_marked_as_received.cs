using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Internals.TransactionsBX;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._internal.Transport;
using Compze.Tessaging._private.Routing;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.TessageBus;
using Compze.Tessaging.TessageBus._private;
using Compze.Tessaging.TessageBus._private.Outbox;
using Compze.Tessaging.TessageTypes;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;
using Compze.TypeIdentifiers;
using Compze.Underscore;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications;

public class Given_a_tommand_its_receiver_handled_that_its_sender_has_not_marked_as_received : UniversalTestBase
{
   static readonly TimeSpan ConnectionTimeout = TimeSpan.FromSeconds(15);

   readonly IDependencyInjectionContainer _rootContainer;
   readonly IThreadGate _tommandHandlerThreadGate = IThreadGate.NewOpen(WaitTimeout.Seconds(30), "TommandHandlerThreadGate");
   TestingEndpointHost? _host;
   ExactlyOnceEndpoint _sender = null!;
   ExactlyOnceEndpoint _receiver = null!;

   //One root container for every host the specification builds, so that each endpoint retains its pooled database across them.
   public Given_a_tommand_its_receiver_handled_that_its_sender_has_not_marked_as_received() =>
      _rootContainer = TestEnv.DIContainer.CreateTestingContainerBuilder()
                              ._mutate(it => it.Registrar.RegisterMatrixDbPoolIfNeeded())
                              .Build();

   protected override async Task InitializeAsyncInternal()
   {
      BuildHost();
      var tommand = new UnacknowledgedTommand();
      var serializedTommand = _sender.ServiceLocator.Resolve<TessagingSerializer>().SerializeTessage(tommand);
      var tommandTypeId = _sender.ServiceLocator.Resolve<ITypeMap>().GetId(tommand.GetType());

      var senderPeerRegistry = _sender.ServiceLocator.Resolve<ITessagingSqlLayer.IPeerRegistrySqlLayer>();
      await senderPeerRegistry.InitAsync();
      await TransactionScopeBX.ExecuteAsync(() => senderPeerRegistry.SaveAdvertisementAsync(ReceiverDeclaration.Id, new HashSet<string> { tommandTypeId.CanonicalString }, CancellationToken.None));

      var senderOutbox = _sender.ServiceLocator.Resolve<ITessagingSqlLayer.IOutboxSqlLayer>();
      await senderOutbox.InitAsync();
      await TransactionScopeBX.ExecuteAsync(() => senderOutbox.SaveTessageAsync(new ITessagingSqlLayer.OutboxTessageWithReceivers(serializedTommand, tommandTypeId, tommand.Id, [ReceiverDeclaration.Id]), CancellationToken.None));
      var round = await _sender.ServiceLocator.Resolve<Outbox.ITessageStorage>().NumberCommittedTessagesAsync(maxCount: 10, CancellationToken.None);
      round.NumberedTessages.Single().Tessage.DeliveryStreamSequenceNumber.Must().Be(1L);

      var receiverInbox = _receiver.ServiceLocator.Resolve<ITessagingSqlLayer.IInboxSqlLayer>();
      await receiverInbox.InitAsync();
      var position = new DeliveryStreamPosition(SenderDeclaration.Id, sequenceNumber: 1, predecessorSequenceNumber: 0);
      var batch = new InboxBatch([(tommand.Id, tommandTypeId, serializedTommand, position)]);
      (await receiverInbox.AdmitAsync(batch)).NewTessages.Must().Be(1);
      (await receiverInbox.DeleteHandledAsync(tommand.Id, CancellationToken.None)).Must().Be(1);
   }

   protected override async Task DisposeAsyncInternal()
   {
      if(_host != null) await _host.DisposeAsync();
      await _rootContainer.DisposeAsync();
   }

   void BuildHost()
   {
      _host = MatrixEndpointHost.Create(_rootContainer);
      _sender = _host.RegisterEndpoint(new SenderDeclaration());
      _receiver = _host.RegisterEndpoint(new ReceiverDeclaration(this));
   }

   public class when_the_endpoints_start_again : Given_a_tommand_its_receiver_handled_that_its_sender_has_not_marked_as_received
   {
      AggregateException? _hostDisposalException;
      IReadOnlyList<ITessagingSqlLayer.UndeliveredTessage> _undeliveredTessagesAfterHostDisposal = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await _host!.StartAsync();
         await AwaitSenderConnectionAsync();
         _hostDisposalException = await CaptureHostDisposalExceptionAsync();
         _undeliveredTessagesAfterHostDisposal = await GetUndeliveredTessagesAsync();
      }

      async Task AwaitSenderConnectionAsync()
      {
         var senderRouter = _sender.ServiceLocator.Resolve<ITessagingRouter>();
         var deadline = DateTime.UtcNow + ConnectionTimeout;
         while(!senderRouter.HasLiveConnectionTo(ReceiverDeclaration.Id))
         {
            if(DateTime.UtcNow > deadline) throw new TimeoutException($"The Sender had no connection to the Receiver {ConnectionTimeout} after the host started.");
            await Task.Delay(TimeSpan.FromMilliseconds(10));
         }
      }

      async Task<AggregateException?> CaptureHostDisposalExceptionAsync()
      {
         var host = _host!;
         _host = null;
         try
         {
            await host.DisposeAsync();
            return null;
         }
         catch(AggregateException exception)
         {
            return exception;
         }
      }

      async Task<IReadOnlyList<ITessagingSqlLayer.UndeliveredTessage>> GetUndeliveredTessagesAsync()
      {
         BuildHost();
         var senderOutbox = _sender.ServiceLocator.Resolve<ITessagingSqlLayer.IOutboxSqlLayer>();
         await senderOutbox.InitAsync();
         return await senderOutbox.GetUndeliveredTessagesForEndpointAsync(ReceiverDeclaration.Id, CancellationToken.None);
      }

      [PCT] public void the_receiver_does_not_handle_the_tommand_again() => _tommandHandlerThreadGate.Passed.Must().Be(0);
      [PCT] public void disposing_the_host_reports_no_failure() => _hostDisposalException.Must().BeNull();
      [PCT] public void the_sender_has_marked_the_tommand_as_received_once_the_host_is_disposed() => _undeliveredTessagesAfterHostDisposal.Must().BeEmpty();
   }

   class SenderDeclaration : ExactlyOnceEndpointDeclaration<SenderDeclaration>, IEndpointIdentity
   {
      public static string Name => "Sender";
      public static EndpointId Id => new(Guid.Parse("B3F139F9-479E-474D-B57F-43F4DBCEF1F7"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();
   }

   class ReceiverDeclaration : ExactlyOnceEndpointDeclaration<ReceiverDeclaration>, IEndpointIdentity
   {
      public static string Name => "Receiver";
      public static EndpointId Id => new(Guid.Parse("DC379043-7D6D-4CF2-AB0A-B7C85AC234D0"));

      readonly Given_a_tommand_its_receiver_handled_that_its_sender_has_not_marked_as_received _specification;
      internal ReceiverDeclaration(Given_a_tommand_its_receiver_handled_that_its_sender_has_not_marked_as_received specification) => _specification = specification;

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();

      protected override void RegisterExactlyOnceTommandHandlers(IExactlyOnceTommandHandlerRegistrar handle) => handle
         .ForTommand((UnacknowledgedTommand _) => _specification._tommandHandlerThreadGate.AwaitPassThroughAsync());
   }
}

public class UnacknowledgedTommand : Remotable.ExactlyOnce.Tommand;
