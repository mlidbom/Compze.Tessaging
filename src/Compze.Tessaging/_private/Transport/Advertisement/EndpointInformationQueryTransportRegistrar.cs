using Compze.DependencyInjection;
using Compze.DependencyInjection.Abstractions;
using Compze.TypeIdentifiers;
using Compze.TypeIdentifiers.DependencyInjection;

namespace Compze.Tessaging._private.Transport.Advertisement;

static class EndpointInformationQueryTransportRegistrar
{
   public static IComponentRegistrar RegisterEndpointInformationQueryTransportIfMissing(this IComponentRegistrar registrar)
      => registrar.IsRegistered<IEndpointInformationQueryTransport>()
            ? registrar
            : registrar.RequireMappedTypesFromAssemblyContaining<EndpointInformationQuery>()
                       .Register(Singleton.For<IEndpointInformationQueryTransport>()
                                          .CreatedBy((IEndpointTransportClient transportClient, ITypeMap typeMap) => new EndpointInformationQueryTransport(transportClient, typeMap)));
}
