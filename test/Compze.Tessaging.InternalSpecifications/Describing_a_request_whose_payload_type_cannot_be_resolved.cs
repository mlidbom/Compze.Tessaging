using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.Must;
using Compze.Tessaging._private.Transport;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.BestEffort;
using Compze.Tests.Infrastructure.XUnit;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging.InternalSpecifications;

public class Describing_a_request_whose_payload_type_cannot_be_resolved
{
   sealed class Receiver : BestEffortEndpointDeclaration<Receiver>, IEndpointIdentity
   {
      public static string Name => nameof(Describing_a_request_whose_payload_type_cannot_be_resolved);
      public static EndpointId Id { get; } = new(Guid.Parse("3c7f0e52-94ab-4d1e-8b06-d25a9e614f73"));
      protected override void RegisterComponents(IComponentRegistrar registrar) => registrar.RequireTessagingInternalSpecificationTypeMappings();
   }

   static async Task<string> DescribeAsync(string payloadTypeId)
   {
      await using var host = MatrixEndpointHost.Create();
      var receiver = host.RegisterEndpoint(new Receiver());
      var request = new TransportRequest(TransportRequestKind.EndpointDiscoveryQuery, TessageId.New(), payloadTypeId, "Sender.UnknownTuery (Sender 1.0.0.0)", "{}");
      return request.Describe(receiver.ServiceLocator.Resolve<ITypeMap>());
   }

   [PCT] public async Task returns_the_type_id_and_the_senders_name_if_the_type_is_not_mapped() =>
      (await DescribeAsync("b1f0a7de-3c52-4e69-9d08-7a4c5e2f6b31, 0")).Must().Be("EndpointDiscoveryQuery type id b1f0a7de-3c52-4e69-9d08-7a4c5e2f6b31, 0 (Sender.UnknownTuery (Sender 1.0.0.0))");

   [PCT] public async Task returns_the_type_id_and_the_senders_name_if_the_type_id_is_invalid() =>
      (await DescribeAsync("not a type id")).Must().Be("EndpointDiscoveryQuery type id not a type id (Sender.UnknownTuery (Sender 1.0.0.0))");
}
