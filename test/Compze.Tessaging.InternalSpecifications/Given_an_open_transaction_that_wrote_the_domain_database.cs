using Compze.Tests.Infrastructure.Matrix;
using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Internals.TransactionsBX;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.ExactlyOnce;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.Peers._internal;
using Compze.Tessaging.TessageBus._private;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging._internal.Transport;
using Compze.Tessaging._private.Transport.Advertisement;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Diagnostics;
using Compze.Tests.Infrastructure.XUnit;
using Compze.TypeIdentifiers;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.InternalSpecifications;

public class Given_an_open_transaction_that_wrote_the_domain_database : UniversalTestBase
{
   static readonly EndpointId UndiscoveredPeerId = new(Guid.Parse("CEA2F22C-1E90-438D-9318-5A46774ABF9A"));
   static readonly EndpointId AdmittedTommandSenderId = new(Guid.Parse("0599BC53-7A41-461C-968B-37C7D73F9B75"));

   readonly TestingEndpointHost _host;
   readonly ExactlyOnceEndpoint _endpoint;

   public Given_an_open_transaction_that_wrote_the_domain_database()
   {
      _host = MatrixEndpointHost.Create();
      _endpoint = _host.RegisterEndpoint(new RecordingEndpointDeclaration());
   }

   class RecordingEndpointDeclaration : ExactlyOnceEndpointDeclaration<RecordingEndpointDeclaration>, IEndpointIdentity
   {
      public static string Name => "RecordingEndpoint";
      public static EndpointId Id => new(Guid.Parse("ADAF11CA-4BF6-45AB-9BD7-6AD00D8AD02B"));

      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();
   }

   protected override async Task InitializeAsyncInternal() => await _host.StartAsync();
   protected override async Task DisposeAsyncInternal() => await _host.DisposeAsync();

   [PCT] public async Task recording_a_never_discovered_peers_advertisement_completes_while_the_transaction_is_still_open()
   {
      var inbox = _endpoint.ServiceLocator.Resolve<ITessagingSqlLayer.IInboxSqlLayer>();
      var peerRegistry = _endpoint.ServiceLocator.Resolve<IPeerRegistry>();

      var tommand = new OpenTransactionTommand();
      var serializedTommand = _endpoint.ServiceLocator.Resolve<TessagingSerializer>().SerializeTessage(tommand);
      var tommandTypeId = _endpoint.ServiceLocator.Resolve<ITypeMap>().GetId(tommand.GetType());

      await TransactionScopeBX.ExecuteAsync(async () =>
      {
         //The transaction writes an inbox admission, which is the same kind of write as the claim of a handling transaction.
         var position = new DeliveryStreamPosition(AdmittedTommandSenderId, sequenceNumber: 1, predecessorSequenceNumber: 0);
         var batch = new InboxBatch([(tommand.Id, tommandTypeId, serializedTommand, position)]);
         (await inbox.AdmitAsync(batch)).NewTessages.Must().Be(1);

         //Awaited while the scope is still open. If recording the advertisement had to wait for this transaction's write to the
         //domain database, it could never complete before the scope does. The timeout would then expire, and the specification
         //would fail.
         await peerRegistry.RecordAdvertisementAsync(new EndpointInformation("NeverMetPeer", UndiscoveredPeerId, [], new SubscriptionNotificationSupport(Guid.CreateVersion7(), [])), CancellationToken.None)
                           .WaitWithTimeoutDumpAsync(TimeSpan.FromSeconds(10), "recording an undiscovered peer's advertisement inside an open transaction that wrote the domain database");
      });

      peerRegistry.Peers.Single().Id.Must().Be(UndiscoveredPeerId);
   }
}

public class OpenTransactionTommand : Remotable.ExactlyOnce.Tommand;
