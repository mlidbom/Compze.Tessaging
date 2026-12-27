using Compze.DependencyInjection;
using Compze.Must;
using Compze.Tessaging.Peers;
using Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;
using Compze.Tests.Infrastructure.XUnit;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging.IntegrationSpecifications.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;

public class Peer_registry_tests : EndpointHostTestBase
{
   [PCT] public void After_start_the_backend_knows_the_remote_endpoint_with_the_tommand_type_it_handles_in_its_advertisement()
   {
      var knownPeer = BackendEndpoint.ServiceLocator.Resolve<IKnownPeers>().Peers
                                          .Single(peer => peer.Id.Equals(RemoteEndpointDeclaration.Id));

      var typeMap = BackendEndpoint.ServiceLocator.Resolve<ITypeMap>();
      knownPeer.HandledTessageTypes.Contains(typeMap.GetId(typeof(RemoteExactlyOnceTommand)).CanonicalString).Must().BeTrue();
   }

   [PCT] public void The_remote_endpoint_stores_the_backends_typermedia_types_in_the_same_advertisement_as_its_tessaging_ones()
   {
      var knownBackend = RemoteEndpoint.ServiceLocator.Resolve<IKnownPeers>().Peers
                                            .Single(peer => peer.Id.Equals(BackendEndpointDeclaration.Id));

      var typeMap = BackendEndpoint.ServiceLocator.Resolve<ITypeMap>();
      IReadOnlyList<Type> backendTypermediaTypes = [typeof(ReceivePaymentTommand), typeof(SampleTuery), typeof(SampleAtMostOnceTypermediaTommandWithResult)];

      backendTypermediaTypes.All(typermediaType => knownBackend.HandledTessageTypes.Contains(typeMap.GetId(typermediaType).CanonicalString)).Must().BeTrue();
   }
}
